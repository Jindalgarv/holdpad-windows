# Contributing

Bug reports, ideas and pull requests are welcome.

## Build and test

You need the .NET 10 SDK.

```powershell
dotnet test tests/HoldPad.Core.Tests     # the decisions
dotnet publish src/HoldPad -c Release -r win-x64 -o build
.\build\HoldPad.exe --self-test result   # the app
```

The self-test plays pretend fingers through the real app. It saves a picture of each step and a list of results in the folder you name. It doesn't change your volume, brightness or settings, and it stops its own pretend clicks before they reach anything. Leave the keyboard and mouse alone for the half minute it takes.

The app also builds on a Mac or Linux with the same commands, but it only runs on Windows.

## Where things go

- Decisions belong in `HoldPad.Core`, with a test. It must not use anything from Windows.
- Anything that talks to Windows belongs in `HoldPad`.
- Nothing slow may run on the hook thread in `InputHooks.cs`. Windows waits for it on every key press.
- Warnings count as errors.
- Please don't add packages. `System.Management`, from Microsoft, is the only one in the app.

## Ideas for a first change

- Brightness for external screens
- Different buttons and shapes for different apps
- A slider along the bottom edge
- Tuning the shape matching with real drawings

## Reporting a bug

Open **Touchpad check…** from the menu, choose **Copy these details** and paste them. Add your laptop's model, and what you did, expected and saw.
