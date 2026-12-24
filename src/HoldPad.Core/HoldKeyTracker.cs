namespace HoldPad.Core;

public enum PadChange { None, Open, Close }

/// <summary>What to press again on the person's behalf, because the real press was kept back.</summary>
public enum Retype
{
    None,
    /// <summary>The hold key down and up.</summary>
    Tap,
    /// <summary>The hold key down, followed by the key press being handled.</summary>
    HoldThenThis,
}

/// <summary>What to do with one key event.</summary>
/// <param name="Swallow">Stop the event, so other apps never see it.</param>
/// <param name="StartTimer">Call <see cref="HoldKeyTracker.TimerEnded"/> after <see cref="HoldKeyTracker.LongPress"/> seconds.</param>
public readonly record struct KeyAnswer(
    bool Swallow, PadChange Pad = PadChange.None, Retype Retype = Retype.None, bool StartTimer = false);

/// <summary>
/// Tells holding the key apart from normal typing.
///
/// A modifier opens the pad at once. Any other key is kept back first: a quick release or another key
/// means it was typing, so it is typed late. If neither happens in time, the pad opens instead.
/// </summary>
public sealed class HoldKeyTracker(HoldKey key)
{
    /// <summary>How long an ordinary key must be down, in seconds.</summary>
    public const double LongPress = 0.3;
    /// <summary>A modifier released sooner than this, without touching the pad, still does its normal job.</summary>
    public const double QuickTap = 0.25;

    private enum State
    {
        Idle,
        /// <summary>An ordinary key is down, but it isn't a long press yet.</summary>
        Waiting,
        /// <summary>The pad is open.</summary>
        Held,
        /// <summary>The key is being used normally. Leave it alone until it is released.</summary>
        Typing,
        /// <summary>The pad was closed while the key was still down.</summary>
        Ignoring,
    }

    private static readonly KeyAnswer Pass = new(false);
    private static readonly KeyAnswer Stop = new(true);

    private State state = State.Idle;

    public bool IsHeld => state == State.Held;
    public bool IsTyping => state == State.Typing;

    /// <summary>Windows sends the same event again and again while a key is down, so only the first one counts.</summary>
    public KeyAnswer HoldKeyDown(bool otherModifiersDown)
    {
        switch (state)
        {
            case State.Typing:
                return Pass;
            case State.Waiting or State.Held or State.Ignoring:
                return Stop;
        }
        // Shortcuts such as Ctrl+Space never open the pad.
        if (otherModifiersDown)
        {
            state = State.Typing;
            return Pass;
        }
        if (key.IsModifier)
        {
            state = State.Held;
            return new KeyAnswer(true, PadChange.Open);
        }
        state = State.Waiting;
        return new KeyAnswer(true, StartTimer: true);
    }

    /// <param name="wasQuickAndUnused">The pad was open for less than <see cref="QuickTap"/> and never touched.</param>
    public KeyAnswer HoldKeyUp(bool wasQuickAndUnused)
    {
        var last = state;
        state = State.Idle;
        return last switch
        {
            State.Waiting => new KeyAnswer(true, Retype: Retype.Tap),
            State.Held => new KeyAnswer(true, PadChange.Close,
                key.IsModifier && wasQuickAndUnused ? Retype.Tap : Retype.None),
            State.Ignoring => Stop,
            _ => Pass,
        };
    }

    /// <summary>Another key went down.</summary>
    public KeyAnswer OtherKeyDown()
    {
        // Fast typists press the next key before letting go of the last.
        if (state == State.Waiting)
        {
            state = State.Typing;
            return new KeyAnswer(true, Retype: Retype.HoldThenThis);
        }
        // Right Alt types symbols on many keyboards, so give it back as soon as it's used that way.
        if (state == State.Held && key.IsModifier)
        {
            state = State.Typing;
            return new KeyAnswer(true, PadChange.Close, Retype.HoldThenThis);
        }
        return Pass;
    }

    public KeyAnswer TimerEnded()
    {
        if (state != State.Waiting) return Pass;
        state = State.Held;
        return new KeyAnswer(false, PadChange.Open);
    }

    /// <summary>Closes the pad, for example because the screen was locked. Returns whether it was open.</summary>
    public bool LetGo()
    {
        var wasHeld = state == State.Held;
        if (state is State.Held or State.Waiting) state = State.Ignoring;
        return wasHeld;
    }
}
