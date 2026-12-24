# Design

HoldPad for Windows does the same job as [HoldPad for Mac](https://github.com/jindalgarv/holdpad), with the same zones, timings and shape matching. It's a separate program because every part that touches the system is different.

## Parts

```
touchpad ─ TouchpadReader ─┐
                           ├─ PadController ─ PadSession ─ events ─┬─ Overlay
keyboard ─ InputHooks ─────┘                                       └─ Desktop (sound, screen, actions)
```

`HoldPad.Core` makes the decisions and knows nothing about Windows, so its tests run anywhere. `PadSession` takes finger positions and gives back events such as “the right slider moved by 0.02”.

## Choices

**Reading the touchpad: Raw Input.** Windows documents it, it works while other apps are in front, and it needs no driver or administrator rights. It only works with precision touchpads. Some touchpads fit one finger in each report, so `TouchFrames` waits until it has them all.

**Watching the key: a low-level keyboard hook.** The hook stops the hold key, then types it again if you turn out to be using it for something else. `HoldKeyTracker` decides which. On keyboards with Alt Gr, Windows adds a pretend left Ctrl to right Alt, and the hook keeps the two together.

**Keeping the pointer still: a low-level mouse hook.** It exists only while the pad is open, so it can't slow the pointer at other times. It stays on for a moment after a gesture to catch a late tap-to-click.

**The hooks have their own thread.** Windows waits for them on every key press and removes a hook that takes too long. The thread never draws, reads files or waits for anything.

**Brightness runs in the background.** Windows can take a while to answer. While one change is on its way, only the newest one after it is kept.

**A bad settings file is never overwritten.** HoldPad keeps the last good settings, says what's wrong, and refuses to save over the file until it's fixed.

**A pad that explains itself.** The on-screen pad has the same proportions as the real zones. Amber always means “your finger is doing this”.

## Limits

- Administrator windows hide their keys from HoldPad. Running HoldPad as administrator would fix that, but it would also give every shape and button administrator rights.
- `HoldPad.exe` isn't signed, so Windows may warn before opening a downloaded copy.
- Brightness covers the built-in screen only.

## How it's checked

- Unit tests cover `HoldPad.Core`.
- `HoldPad.exe --self-test` plays fingers, keys and clicks through the real app and saves pictures. It runs on every push.
- A real touchpad can only be checked by hand. **Touchpad check…** in the menu is there for that.
