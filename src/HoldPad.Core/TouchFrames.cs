namespace HoldPad.Core;

/// <summary>One finger as a touchpad reports it, before it's known whether the frame is complete.</summary>
/// <param name="IsDown">False in the report that says the finger has just lifted, and for resting palms.</param>
public readonly record struct TouchContact(int Id, double X, double Y, bool IsDown);

/// <summary>
/// Puts touchpad reports together into frames. A touchpad with room for only one or two fingers per
/// report spreads a frame over several: the first says how many fingers to expect, the rest say zero.
/// </summary>
public sealed class TouchFrames
{
    private readonly List<PadTouch> touches = [];
    private int expected;

    /// <summary>Adds one report. Returns every finger on the pad once the frame is complete, or null until then.</summary>
    public IReadOnlyList<PadTouch>? Add(int contactCount, IReadOnlyList<TouchContact> contacts)
    {
        if (contactCount > 0)
        {
            touches.Clear();
            expected = contactCount;
        }
        if (expected == 0) return null;

        // Slots beyond the expected count hold leftovers from earlier frames.
        var used = Math.Min(expected, contacts.Count);
        for (var i = 0; i < used; i++)
        {
            var contact = contacts[i];
            if (!contact.IsDown) continue;
            // Touchpads count down from the top. HoldPad counts up from the bottom.
            touches.Add(new PadTouch(contact.Id, new PadPoint(contact.X, 1 - contact.Y)));
        }
        expected -= used;
        return expected == 0 ? touches.ToArray() : null;
    }
}
