using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Threading;
using static HoldPad.Native;

namespace HoldPad;

/// <summary>
/// Watches the hold key, and keeps the pointer still and clicks away while a finger uses the pad.
///
/// Windows waits for these hooks on every key press and pointer movement, so they run on a thread of
/// their own that never draws or waits. The mouse hook exists only while the pad is open.
/// </summary>
internal sealed unsafe class InputHooks : IDisposable
{
    /// <summary>How long after a gesture a tap-to-click can still arrive.</summary>
    private static readonly TimeSpan LateClick = TimeSpan.FromSeconds(0.35);
    /// <summary>The extra left Ctrl that Windows sends with Alt Gr has its own scan code.</summary>
    private const int AltGrScanCode = 0x21D;
    private static readonly int[] ModifierKeys = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];

    private readonly Dispatcher dispatcher;
    private readonly ConcurrentQueue<Action> work = new();
    private readonly Thread thread;
    private uint threadId;

    // Used only on the hook thread. The callbacks are kept here so they aren't garbage collected.
    private readonly HookProc keyboardProc;
    private readonly HookProc mouseProc;
    private readonly WinEventProc desktopProc;
    private readonly HashSet<int> stoppedKeys = [];
    private nint keyboardHook, mouseHook;
    private nint longPressTimer, mouseOffTimer;
    private HoldKey holdKey;
    private HoldKeyTracker tracker;
    private KeyboardHookData holdKeyPress;
    private bool altGrWasPassed;
    private bool isPaused;
    private Action<int>? recorder;
    private long openedAt;
    private int stoppedButton;

    // Written by the app's main thread and read by the hook thread.
    private volatile bool holdsPointer, blocksClicks, wasUsed;
    private long clicksBlockedUntil;

    public InputHooks(Dispatcher dispatcher, HoldKey key)
    {
        this.dispatcher = dispatcher;
        holdKey = key;
        tracker = new HoldKeyTracker(key);
        keyboardProc = OnKey;
        mouseProc = OnMouse;
        desktopProc = (_, _, _, _, _, _, _) => LetGo();

        using var ready = new ManualResetEventSlim();
        thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Input hooks", Priority = ThreadPriority.Highest };
        thread.Start();
        ready.Wait();
    }

    /// <summary>The pad should open or close. Raised on the main thread.</summary>
    public event Action<bool>? HeldChanged;

    /// <summary>Whether Windows accepted the keyboard hook.</summary>
    public bool IsRunning => keyboardHook != 0;

    public void SetHoldKey(HoldKey key) => Post(() =>
    {
        if (key == holdKey) return;
        LetGo();
        holdKey = key;
        tracker = new HoldKeyTracker(key);
    });

    /// <summary>While a new key is being chosen, passes each key pressed to <paramref name="onKey"/> instead of using it.</summary>
    public void Record(Action<int>? onKey) => Post(() =>
    {
        LetGo();
        recorder = onKey;
        isPaused = onKey != null;
    });

    /// <summary>Closes the pad if it's open, for example because the screen was locked.</summary>
    public void Release() => Post(LetGo);

    /// <summary>Says what the finger is doing, so the mouse hook knows what to stop.</summary>
    public void SetPointer(bool isHeld, bool clicksBlocked)
    {
        if (blocksClicks && !clicksBlocked)
            Volatile.Write(ref clicksBlockedUntil, Stopwatch.GetTimestamp() + (long)(LateClick.TotalSeconds * Stopwatch.Frequency));
        if (isHeld) wasUsed = true;
        holdsPointer = isHeld;
        blocksClicks = clicksBlocked;
    }

    public void Dispose()
    {
        PostThreadMessageW(threadId, WM_QUIT, 0, 0);
        thread.Join(1000);
    }

    // The hook thread

    private void Post(Action action)
    {
        work.Enqueue(action);
        PostThreadMessageW(threadId, WM_APP, 0, 0);
    }

    private void Run(ManualResetEventSlim ready)
    {
        threadId = GetCurrentThreadId();
        // Asking for a message creates the thread's queue, so Post works from now on.
        PeekMessageW(out _, 0, 0, 0, 0);
        keyboardHook = SetWindowsHookExW(WH_KEYBOARD_LL, keyboardProc, GetModuleHandleW(null), 0);
        // Administrator prompts and the lock screen hide the key's release, so close the pad when one appears.
        var desktopHook = SetWinEventHook(EVENT_SYSTEM_DESKTOPSWITCH, EVENT_SYSTEM_DESKTOPSWITCH, 0, desktopProc, 0, 0, 0);
        ready.Set();

        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            if (message.Id == WM_APP)
            {
                while (work.TryDequeue(out var action)) action();
            }
            else if (message.Id == WM_TIMER && message.W == longPressTimer)
            {
                StopTimer(ref longPressTimer);
                Apply(tracker.TimerEnded(), default);
            }
            else if (message.Id == WM_TIMER && message.W == mouseOffTimer)
            {
                StopTimer(ref mouseOffTimer);
                if (!tracker.IsHeld) RemoveMouseHook();
            }
            else
            {
                DispatchMessageW(message);
            }
        }

        UnhookWinEvent(desktopHook);
        UnhookWindowsHookEx(keyboardHook);
        RemoveMouseHook();
    }

    private static void StopTimer(ref nint timer)
    {
        if (timer != 0) KillTimer(0, timer);
        timer = 0;
    }

    private void LetGo()
    {
        StopTimer(ref longPressTimer);
        if (tracker.LetGo()) SetHeld(false);
    }

    private void SetHeld(bool held)
    {
        StopTimer(ref mouseOffTimer);
        if (held)
        {
            openedAt = Stopwatch.GetTimestamp();
            wasUsed = false;
            stoppedButton = 0;
            if (mouseHook == 0) mouseHook = SetWindowsHookExW(WH_MOUSE_LL, mouseProc, GetModuleHandleW(null), 0);
        }
        else
        {
            holdsPointer = false;
            // Stay on briefly to catch a late tap-to-click.
            mouseOffTimer = SetTimer(0, 0, (int)LateClick.TotalMilliseconds + 100, 0);
        }
        dispatcher.BeginInvoke(DispatcherPriority.Send, () => HeldChanged?.Invoke(held));
    }

    private void RemoveMouseHook()
    {
        if (mouseHook != 0) UnhookWindowsHookEx(mouseHook);
        mouseHook = 0;
    }

    private nint OnKey(int code, nint w, nint l)
    {
        if (code < 0) return CallNextHookEx(keyboardHook, code, w, l);
        ref var key = ref *(KeyboardHookData*)l;
        var isDown = w is WM_KEYDOWN or WM_SYSKEYDOWN;
        var stop = key.ExtraInfo != Keyboard.Marker && ShouldStop(key, isDown);
        return stop ? 1 : CallNextHookEx(keyboardHook, code, w, l);
    }

    private bool ShouldStop(in KeyboardHookData key, bool isDown)
    {
        var isAltGrExtra = key.VirtualKey == 0xA2 && key.ScanCode == AltGrScanCode;
        if (isPaused) return !isAltGrExtra ? RecordKey(key.VirtualKey, isDown) : true;

        if (isAltGrExtra && holdKey == HoldKey.RightAlt)
        {
            // It belongs to right Alt, so it goes wherever right Alt goes.
            if (!isDown) return !altGrWasPassed;
            altGrWasPassed = tracker.IsTyping || OtherModifiersAreDown();
            return !altGrWasPassed;
        }

        KeyAnswer answer;
        if (key.VirtualKey == holdKey.VirtualKey)
        {
            if (isDown)
            {
                holdKeyPress = key;
                answer = tracker.HoldKeyDown(OtherModifiersAreDown());
            }
            else
            {
                var isQuick = Stopwatch.GetElapsedTime(openedAt).TotalSeconds < HoldKeyTracker.QuickTap;
                answer = tracker.HoldKeyUp(isQuick && !wasUsed);
            }
        }
        else if (isDown)
        {
            answer = tracker.OtherKeyDown();
        }
        else
        {
            return false;
        }
        Apply(answer, key);
        return answer.Swallow;
    }

    private void Apply(KeyAnswer answer, KeyboardHookData key)
    {
        if (answer.StartTimer)
        {
            StopTimer(ref longPressTimer);
            longPressTimer = SetTimer(0, 0, (int)(HoldKeyTracker.LongPress * 1000), 0);
        }
        else if (answer.Retype != Retype.None)
        {
            StopTimer(ref longPressTimer);
        }

        if (answer.Pad != PadChange.None) SetHeld(answer.Pad == PadChange.Open);

        if (answer.Retype == Retype.Tap) Keyboard.Send([Again(holdKeyPress), Again(holdKeyPress, isUp: true)]);
        if (answer.Retype == Retype.HoldThenThis) Keyboard.Send([Again(holdKeyPress), Again(key)]);
    }

    private static Input Again(in KeyboardHookData key, bool isUp = false) =>
        Keyboard.Event(key.VirtualKey, key.ScanCode, (key.Flags & 1) != 0, isUp);

    /// <summary>Stops the keys pressed while recording, and their releases, but no release of an earlier press.</summary>
    private bool RecordKey(int virtualKey, bool isDown)
    {
        if (!isDown) return stoppedKeys.Remove(virtualKey);
        if (stoppedKeys.Add(virtualKey) && recorder is { } record) dispatcher.BeginInvoke(() => record(virtualKey));
        return true;
    }

    private bool OtherModifiersAreDown()
    {
        foreach (var key in ModifierKeys)
            if (key != holdKey.VirtualKey && GetAsyncKeyState(key) < 0) return true;
        return false;
    }

    private nint OnMouse(int code, nint w, nint l)
    {
        if (code >= 0 && ShouldStopMouse((int)w)) return 1;
        return CallNextHookEx(mouseHook, code, w, l);
    }

    private bool ShouldStopMouse(int message)
    {
        switch (message)
        {
            case WM_MOUSEMOVE:
                return holdsPointer;
            case WM_LBUTTONDOWN or WM_RBUTTONDOWN:
                if (!blocksClicks && Stopwatch.GetTimestamp() >= Volatile.Read(ref clicksBlockedUntil)) return false;
                stoppedButton = message;
                return true;
            // A stopped press needs its release stopped too. Any other release must get through.
            case WM_LBUTTONUP or WM_RBUTTONUP when stoppedButton == message - 1:
                stoppedButton = 0;
                return true;
            default:
                return false;
        }
    }
}
