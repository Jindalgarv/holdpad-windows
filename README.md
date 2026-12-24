<p align="center">
  <img src="docs/icon.png" width="128" alt="">
</p>

<h1 align="center">HoldPad for Windows</h1>

<p align="center">
  <strong>Hold a key and your laptop's touchpad becomes a control pad.</strong><br>
  Slide for volume, tap for the next song, draw a circle for a screenshot.<br>
  Let go and it's a touchpad again.
</p>

<p align="center">
  <a href="https://github.com/jindalgarv/holdpad-windows/actions/workflows/ci.yml"><img src="https://github.com/jindalgarv/holdpad-windows/actions/workflows/ci.yml/badge.svg" alt="Build and test"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-333" alt="Windows 10 or 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-f5a623" alt="MIT licence"></a>
</p>

<p align="center">
  <img src="docs/pad.png" width="560" alt="The pad: three media buttons along the top, a brightness slider on the left, and a finger sliding the volume on the right, with 62% shown in the middle">
</p>

On a Mac? Use [HoldPad for Mac](https://github.com/jindalgarv/holdpad).

## What you can do

Hold **right Alt** and use one finger:

| Where | What happens |
|---|---|
| **Left edge** | Slide to change the brightness |
| **Right edge** | Slide to change the volume |
| **Top** | Tap for previous, play/pause or next |
| **Middle** | Draw a shape to run an action. A circle takes a screenshot and a Z undoes |

- **See what's playing.** The pad shows the title, artist and cover of the current song or video, even when it's paused.
- **Teach it your own shapes.** Each one can press a shortcut, open a program, file or website, or control media.
- **Pick your own key.** Use Alt, Ctrl, Shift or the Windows key, or a long press of an ordinary key such as Space or Caps Lock.
- **Nothing in the way.** Until you hold the key, your touchpad works exactly as before.
- **Private.** No accounts, no tracking and no network code.

> [!NOTE]
> This version is new. It has been checked with automated tests and pretend fingers, but not yet on a real laptop. If you try it, open **Touchpad check** from its menu and [say how it went](https://github.com/jindalgarv/holdpad-windows/issues).

## Install

You need Windows 10 or 11 and a laptop with a **precision touchpad**. Most recent laptops have one. If yours doesn't, HoldPad says so when it starts.

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Git](https://git-scm.com/download/win), then run:

```powershell
git clone https://github.com/jindalgarv/holdpad-windows.git
cd holdpad-windows
dotnet publish src/HoldPad -c Release -r win-x64 -o build
.\build\HoldPad.exe
```

1. HoldPad appears next to the clock. Click the small arrow there if you don't see it.
2. Hold right Alt and slide a finger up the right edge of your touchpad.
3. To open it every time, click the icon and choose **Start with Windows**.

`HoldPad.exe` is a single file that runs on its own, so you can move it anywhere first or give it to a friend. They don't need .NET. Windows may warn them that the publisher is unknown, because the file isn't signed.

**To update,** quit HoldPad, run `git pull` and publish again.

**To remove it,** turn off **Start with Windows**, quit HoldPad and delete the file. Your settings are in `%APPDATA%\HoldPad`.

## Choose the key

Click the icon, open **Hold key** and pick one, or choose **Other key…** and press the key you want.

Alt, Ctrl, Shift and the Windows key open the pad at once. Shortcuts that use them still work, and so do the symbols that right Alt (Alt Gr) types on some keyboards. An ordinary key opens the pad after a 0.3 second press, and a quick tap still types it. Holding it no longer repeats it, so avoid Backspace and the arrow keys.

HoldPad has to check every key press to spot yours. It never stores or sends them.

Fn can't be used, because most keyboards don't tell Windows about it.

## Teach it a shape

1. Click the icon and choose **Shapes…**
2. Name the shape and pick what it does.
3. Click **Draw it**, then hold your key and draw the shape three times.

If a drawing doesn't clearly match a shape, nothing happens.

## Change the settings

Choose **Open settings file** from the menu. Changes apply when you save. If there's a mistake in the file, the menu says what it is and your last good settings stay in use.

```json
{
  "holdKey": "rightAlt",
  "leftEdge": "brightness",
  "rightEdge": "volume",
  "buttons": [
    { "title": "Play", "action": { "type": "media", "value": "playPause" } },
    { "title": "Notes", "action": { "type": "open", "value": "notepad" } }
  ]
}
```

| Setting | Values |
|---|---|
| `holdKey` | `rightAlt`, `leftAlt`, `rightCtrl`, `leftCtrl`, `rightShift`, `leftShift`, `rightWin`, `leftWin`, or an ordinary key such as `space` or `f5` |
| `leftEdge`, `rightEdge` | `brightness`, `volume`, `off` |
| `showOverlay` | `true` or `false` |
| `showNowPlaying` | `true` or `false` |
| `buttons` | Up to 8 |

| Action type | Value |
|---|---|
| `media` | `playPause`, `next`, `previous`, `mute` |
| `keys` | A shortcut, such as `win+shift+s` |
| `open` | A program such as `notepad`, a file or folder path, or a web address |

In a path, write `\\` for each `\`.

Read a settings file before you use someone else's. Its actions can open files and press keys on your PC.

## If something doesn't work

Choose **Touchpad check…** from the menu first. It shows each finger as a dot and lists what HoldPad can reach. **Copy these details** gives you text to paste into a bug report.

| Problem | Why |
|---|---|
| “No precision touchpad found” | The touchpad uses an older driver that doesn't share finger positions. Some laptop makers offer a newer one |
| The pad doesn't open in one program | That program is running as administrator. Windows hides its keys from other apps |
| Brightness can't be changed | It works on the laptop's own screen only |
| A song shows no cover | Some apps don't share it with Windows |

Squares and circles look alike to HoldPad, so pick shapes that differ clearly. Two or more fingers always belong to Windows, even with the key held.

## How it works

| Folder | What's inside |
|---|---|
| `src/HoldPad.Core` | Every decision: zones, sliders, the hold key, shape matching, settings. Has unit tests |
| `src/HoldPad` | The Windows app: touchpad, keyboard, sound, screen and the pad itself |

It uses only documented Windows features. [docs/design.md](docs/design.md) explains the choices, and [CONTRIBUTING.md](CONTRIBUTING.md) has ideas for a first change.

## Thanks

[RawInput.Touchpad](https://github.com/emoacht/RawInput.Touchpad) showed how to read a precision touchpad from C#. The shape matching builds on the ideas in the [$1](https://depts.washington.edu/acelab/proj/dollar/index.html) and Protractor recognizers.

## Licence

[MIT](LICENSE)
