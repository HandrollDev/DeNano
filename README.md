# DeNano

Removes Google Chrome's silent ~4 GB Gemini Nano download. Windows only.

## Why this exists

Chrome quietly downloads Gemini Nano — a 4 GB local AI model — into your AppData folder without permission. It's been in the news (Tom's Hardware, Malwarebytes, The Register). This simple and fully open source APP gets rid of it by disabling flags that trigger download or redownload and also removing the ai itself if it has already been downloaded. You can restore the flags if you want to reverse this easily with the restore button in the app. If the flags are active, Chrome will eventually redownload the AI (usually the next time you open the browser, with a few exceptions).

The file lives at:

```
%LOCALAPPDATA%\Google\Chrome\User Data\OptGuideOnDeviceModel\weights.bin
```

You can delete it manually, but Chrome will quietly re-download it. The trick is to disable the related feature flags first, then delete the file. DeNano does both.

## What it does

- Sets 7 Gemini Nano feature flags in Chrome's `Local State` to Disabled
- Deletes the cached model files
- Has a Restore button that removes the flag entries again if you change your mind

No network calls, no telemetry, no data sent anywhere. This is just a simple local fix for the problem. The source is in this repo, all 15 files.

## How to use it

1. Download `DeNano.exe` from the [Releases](../../releases) page
2. Close all Chrome windows (or let DeNano close them for you, it'll ask first)
3. Run `DeNano.exe`
4. Click **Remove Nano**

That's it. You can hit **Restore Nano** any time to undo.

## Requirements

- Windows 10 or 11
- Google Chrome installed (other Chromium-based browsers like Edge, Brave, Opera are not yet supported)
- No installer, no .NET runtime to install — the exe is self-contained

## Antivirus and SmartScreen warnings

DeNano isn't code-signed yet, which means a few things to be upfront about:

- **Windows SmartScreen will likely show a warning on first launch** ("Windows protected your PC"). Click *More info* and then *Run anyway*. SmartScreen does this for any unsigned downloaded executable, no matter what it does, until enough people have downloaded it.
- **Some antivirus programs flag it as a false positive.** Norton in particular uses an aggressive heuristic that hits almost every .NET 8 self-contained application as `Win64:Malware-Gen`. It's not specific to DeNano. Windows Defender, the built-in antivirus on Windows 11, generally doesn't flag it.

If you don't want to trust an unsigned binary from a random person on the internet, that's reasonable. Two options:

- Read the source. It's small. The flag changes and the folder delete are in `DeNano.Core/Remover.cs`. The Chrome-closing is in `DeNano.Core/ChromeProcessManager.cs` — graceful only, no force-kill.
- Build it yourself, see below.

Eventually this will get code-signed and the warnings go away. Code signing costs money. But if people find the app useful and want to donate we can hurry along the process.

## Building it yourself

```
git clone <this repo>
cd DeNano
dotnet publish DeNano.App/DeNano.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

Needs the .NET 8 SDK. The resulting `dist/DeNano.exe` is identical to the released one.

## License

MIT. Do whatever you want with it.

## Author

Made by [Handroll](https://ko-fi.com/handroll). Feel free to donate if you like it! Thankyou!
