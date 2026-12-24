using static HoldPad.Core.PadEvent;

namespace HoldPad.Core.Tests;

public class PadSessionTests
{
    private readonly PadLayout layout = new(ButtonCount: 3);
    private readonly PadSession session = new();

    private IReadOnlyList<PadEvent> Touch(double x, double y, int id = 1, long device = 1, double at = 0) =>
        session.Update([new PadTouch(id, new PadPoint(x, y))], device, at);

    private IReadOnlyList<PadEvent> Lift(long device = 1, double at = 0.1) => session.Update([], device, at);

    [Fact]
    public void Nothing_happens_until_the_key_is_held()
    {
        Assert.Empty(Touch(0.95, 0.3));
        Assert.Empty(Touch(0.95, 0.6));
        Assert.False(session.HoldsPointer);
        Assert.False(session.BlocksClicks);
    }

    [Fact]
    public void Slider_follows_the_finger()
    {
        session.KeyDown(layout);
        Assert.Equal([new SliderBegan(PadEdge.Right)], Touch(0.95, 0.30));
        Assert.Empty(Touch(0.95, 0.31)); // a resting finger shouldn't drift the level
        Assert.Empty(Touch(0.95, 0.32)); // and the level shouldn't jump when the slide starts
        var moved = Assert.IsType<SliderMoved>(Assert.Single(Touch(0.95, 0.39)));
        Assert.Equal(0.1, moved.Change, 4);
        Assert.True(session.HoldsPointer);
        Assert.Equal([new SliderEnded(PadEdge.Right)], Lift());
        Assert.False(session.HoldsPointer);
    }

    [Fact]
    public void Slider_keeps_the_finger_that_started_on_it()
    {
        session.KeyDown(layout);
        Touch(0.05, 0.3);
        Touch(0.05, 0.4);
        Assert.IsType<SliderMoved>(Assert.Single(Touch(0.40, 0.95)));
    }

    [Fact]
    public void Tap_presses_the_button_under_the_finger()
    {
        session.KeyDown(layout);
        Assert.Equal([new ButtonHighlighted(1)], Touch(0.5, 0.9));
        Assert.True(session.BlocksClicks);
        Assert.Equal([new ButtonPressed(1)], Lift());
    }

    [Fact]
    public void Sliding_off_a_button_cancels_it()
    {
        session.KeyDown(layout);
        Touch(0.5, 0.9);
        Assert.Equal([new ButtonHighlighted(null)], Touch(0.5, 0.5));
        Assert.Equal([new Cancelled()], Lift());
    }

    [Fact]
    public void Long_press_does_not_press_a_button()
    {
        session.KeyDown(layout);
        Touch(0.5, 0.9, at: 0);
        Assert.Equal([new Cancelled()], Lift(at: 1.5));
    }

    [Fact]
    public void Resting_finger_does_not_press_a_button()
    {
        Touch(0.5, 0.9);
        session.KeyDown(layout);
        Assert.Equal([new ButtonHighlighted(1)], Touch(0.5, 0.9));
        Assert.Equal([new Cancelled()], Lift());
        // The next tap is a real one, even if the touchpad reuses the finger's number.
        Touch(0.5, 0.9);
        Assert.Equal([new ButtonPressed(1)], Lift());
    }

    [Fact]
    public void Drawing_ends_when_the_finger_lifts()
    {
        session.KeyDown(layout);
        Assert.Empty(Touch(0.3, 0.6));
        Assert.False(session.BlocksClicks);
        Touch(0.4, 0.5);
        Assert.True(session.BlocksClicks);
        Touch(0.5, 0.3);
        var ended = Assert.IsType<StrokeEnded>(Assert.Single(Lift()));
        Assert.Equal([new(0.3, 0.6), new(0.4, 0.5), new(0.5, 0.3)], ended.Points);
    }

    [Fact]
    public void Releasing_the_key_also_ends_a_drawing()
    {
        session.KeyDown(layout);
        Touch(0.3, 0.6);
        Touch(0.5, 0.3);
        Assert.IsType<StrokeEnded>(Assert.Single(session.KeyUp()));
        Assert.False(session.HoldsPointer);
    }

    [Fact]
    public void Releasing_the_key_does_not_press_a_button()
    {
        session.KeyDown(layout);
        Touch(0.5, 0.9);
        Assert.Equal([new Cancelled()], session.KeyUp());
    }

    [Fact]
    public void Tap_in_the_middle_is_left_alone()
    {
        session.KeyDown(layout);
        Assert.Empty(Touch(0.5, 0.5));
        Assert.False(session.BlocksClicks);
        Assert.Empty(Lift());
    }

    [Fact]
    public void Tiny_scratch_is_ignored()
    {
        session.KeyDown(layout);
        Touch(0.50, 0.50);
        Touch(0.55, 0.50);
        Assert.Equal([new Cancelled()], Lift());
    }

    [Fact]
    public void Second_finger_hands_the_gesture_to_Windows()
    {
        session.KeyDown(layout);
        Touch(0.95, 0.3);
        PadTouch[] two = [new(1, new(0.95, 0.3)), new(2, new(0.6, 0.3))];
        Assert.Equal([new Cancelled()], session.Update(two, 1, 0));
        Assert.False(session.HoldsPointer);
        Assert.Empty(Touch(0.95, 0.5)); // one finger left over shouldn't start a slide
        Assert.Empty(Lift());
        Assert.Equal([new SliderBegan(PadEdge.Right)], Touch(0.95, 0.3));
    }

    [Fact]
    public void A_second_touchpad_cannot_interrupt()
    {
        session.KeyDown(layout);
        Touch(0.95, 0.3, device: 1);
        Assert.Empty(Touch(0.5, 0.5, device: 2));
        Assert.Empty(Lift(device: 2));
        Assert.Equal([new SliderEnded(PadEdge.Right)], Lift(device: 1));
    }

    [Fact]
    public void A_finger_swapped_between_frames_ends_the_first_one()
    {
        session.KeyDown(layout);
        Touch(0.95, 0.3, id: 1);
        Assert.Equal([new SliderEnded(PadEdge.Right)], Touch(0.05, 0.3, id: 2));
        Assert.Equal([new SliderBegan(PadEdge.Left)], Touch(0.05, 0.3, id: 2));
    }
}

public class PadLayoutTests
{
    [Fact]
    public void Zones()
    {
        var layout = new PadLayout(3);
        Assert.Equal(PadZone.ForButton(0), layout.ZoneAt(new(0.02, 0.95))); // buttons win in the corners
        Assert.Equal(PadZone.ForButton(2), layout.ZoneAt(new(1, 1)));
        Assert.Equal(PadZone.ForSlider(PadEdge.Left), layout.ZoneAt(new(0.02, 0.5)));
        Assert.Equal(PadZone.ForSlider(PadEdge.Right), layout.ZoneAt(new(0.98, 0.5)));
        Assert.Equal(PadZone.Canvas, layout.ZoneAt(new(0.5, 0.5)));
    }

    [Fact]
    public void Unused_zones_become_drawing_space()
    {
        var layout = new PadLayout(0, HasLeftSlider: false, HasRightSlider: false);
        Assert.Equal(PadZone.Canvas, layout.ZoneAt(new(0.02, 0.95)));
        Assert.Equal(PadZone.Canvas, layout.ZoneAt(new(0.98, 0.5)));
    }
}

public class TouchFramesTests
{
    private readonly TouchFrames frames = new();

    [Fact]
    public void Flips_the_touchpad_the_right_way_up_and_skips_leftovers()
    {
        var frame = frames.Add(1, [new(4, 0.2, 0.1, true), new(9, 0.7, 0.7, true)]);
        var touch = Assert.Single(frame!);
        Assert.Equal(4, touch.Id);
        Assert.Equal(0.2, touch.Point.X, 6);
        Assert.Equal(0.9, touch.Point.Y, 6);
    }

    [Fact]
    public void Joins_a_frame_that_arrives_in_pieces()
    {
        Assert.Null(frames.Add(3, [new(1, 0.1, 0.1, true)]));
        Assert.Null(frames.Add(0, [new(2, 0.2, 0.2, true)]));
        Assert.Equal([1, 2, 3], frames.Add(0, [new(3, 0.3, 0.3, true)])!.Select(t => t.Id));
        Assert.Null(frames.Add(0, [new(3, 0.3, 0.3, true)]));
    }

    [Fact]
    public void A_lifted_finger_is_gone()
    {
        Assert.Empty(frames.Add(1, [new(1, 0.1, 0.1, false)])!);
        Assert.Equal(2, Assert.Single(frames.Add(2, [new(1, 0.1, 0.1, false), new(2, 0.5, 0.5, true)])!).Id);
    }

    [Fact]
    public void A_missing_piece_does_not_mix_two_frames()
    {
        Assert.Null(frames.Add(2, [new(1, 0.1, 0.1, true)]));
        Assert.Equal(7, Assert.Single(frames.Add(1, [new(7, 0.4, 0.4, true)])!).Id);
    }
}
