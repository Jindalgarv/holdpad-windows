using System.Runtime.InteropServices;

namespace HoldPad;

/// <summary>The parts of Windows that .NET doesn't wrap.</summary>
internal static unsafe partial class Native
{
    // Hooks and messages

    public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    public const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    public const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202;
    public const int WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205;
    public const int WM_TIMER = 0x113, WM_QUIT = 0x12, WM_APP = 0x8000;
    public const int WM_INPUT = 0xFF, WM_INPUT_DEVICE_CHANGE = 0xFE;
    public const uint EVENT_SYSTEM_DESKTOPSWITCH = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardHookData
    {
        public int VirtualKey;
        public int ScanCode;
        public int Flags;
        public int Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Message
    {
        public nint Window;
        public int Id;
        public nint W, L;
        public int Time;
        public Point Point;
        private readonly int reserved;
    }

    public delegate nint HookProc(int code, nint w, nint l);
    public delegate void WinEventProc(nint hook, uint type, nint window, int obj, int child, uint thread, uint time);

    [DllImport("user32", SetLastError = true)]
    public static extern nint SetWindowsHookExW(int type, HookProc callback, nint module, uint thread);
    [DllImport("user32")] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] public static extern nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [DllImport("user32")]
    public static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32")] public static extern int GetMessageW(out Message message, nint window, int first, int last);
    [DllImport("user32")] public static extern bool PeekMessageW(out Message message, nint window, int first, int last, int remove);
    [DllImport("user32")] public static extern nint DispatchMessageW(in Message message);
    [DllImport("user32")] public static extern bool PostThreadMessageW(uint thread, int message, nint w, nint l);
    [DllImport("user32")] public static extern nint SetTimer(nint window, nint id, int milliseconds, nint callback);
    [DllImport("user32")] public static extern bool KillTimer(nint window, nint id);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("kernel32")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? name);

    // Pressing keys

    [StructLayout(LayoutKind.Sequential)]
    public struct Input
    {
        public int Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputData
    {
        [FieldOffset(0)] public KeyInput Key;
        // The largest member of the union. Windows checks the size.
        [FieldOffset(0)] private readonly MouseInput mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public int Flags;
        public int Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        private readonly int x, y, data, flags, time;
        private readonly nuint extraInfo;
    }

    public const int INPUT_KEYBOARD = 1, KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2;

    [DllImport("user32", SetLastError = true)] public static extern int SendInput(int count, Input[] inputs, int size);
    [DllImport("user32")] public static extern int MapVirtualKeyW(int code, int type);

    // Windows on screen

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
    public const nint HWND_TOPMOST = -1;
    public const int SWP_NOSIZE = 1, SWP_NOACTIVATE = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, WorkArea;
        public int Flags;
    }

    [DllImport("user32")] public static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32")] public static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, int flags);
    [DllImport("user32")] public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] public static extern nint MonitorFromPoint(Point point, int flags);
    [DllImport("user32")] public static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    // Touchpad

    public const int RIDEV_INPUTSINK = 0x100, RIDEV_DEVNOTIFY = 0x2000;
    public const int RID_INPUT = 0x10000003, RIDI_PREPARSEDDATA = 0x20000005, RIDI_DEVICEINFO = 0x2000000B;
    public const int RIM_TYPEHID = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputDevice
    {
        public ushort UsagePage, Usage;
        public int Flags;
        public nint Window;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputDeviceListItem
    {
        public nint Device;
        public int Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RawInputHeader
    {
        public int Type, Size;
        public nint Device, W;
    }

    [DllImport("user32", SetLastError = true)]
    public static extern bool RegisterRawInputDevices(RawInputDevice[] devices, int count, int size);
    [DllImport("user32")] public static extern int GetRawInputData(nint input, int command, byte* data, ref int size, int headerSize);
    [DllImport("user32")] public static extern int GetRawInputDeviceInfoW(nint device, int command, byte* data, ref int size);
    [DllImport("user32")] public static extern int GetRawInputDeviceList(RawInputDeviceListItem[]? list, ref int count, int size);

    public const int HIDP_STATUS_SUCCESS = 0x00110000;
    public const int HidInput = 0;

    [DllImport("hid")] public static extern int HidP_GetCaps(byte* preparsed, byte* capabilities);
    [DllImport("hid")] public static extern int HidP_GetValueCaps(int type, byte* caps, ref ushort count, byte* preparsed);
    [DllImport("hid")] public static extern int HidP_GetButtonCaps(int type, byte* caps, ref ushort count, byte* preparsed);
    [DllImport("hid")]
    public static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out int value, byte* preparsed, byte* report, int length);
    [DllImport("hid")]
    public static extern int HidP_GetUsages(int type, ushort page, ushort link, ushort* usages, ref int count, byte* preparsed, byte* report, int length);
}
