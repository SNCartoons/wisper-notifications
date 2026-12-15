# Wisper

A tiny Windows app that keeps a history of your popup notifications.

Windows forgets the popups from Discord, Slack and other apps once they fade. Wisper sits by the clock, saves every popup as it arrives, and lets you click through them later: who it was from, where, and when.

- **New, Read, Archive.** Each notification is a card, newest first. Click one and it moves to Read and shows everything Wisper saved about it.
- **Themed per app.** Discord, Slack, Outlook and Steam cards wear their app's colours. Other apps get a neutral card.
- **Filter by app**, save a card for later, archive it, mark all read.
- **Popups only.** Wisper saves what the popup showed. It never logs into your apps, never reads your chats and never records sound.
- **Stays on your PC.** Everything is saved in one file under `%LOCALAPPDATA%\Wisper`. Nothing is sent anywhere.

## Download and run

1. Open the latest [Release](../../releases), or a build under the [Actions](../../actions) tab, and download `Wisper-win-x64.zip`.
2. Unzip it anywhere and double click `Wisper.exe`. No install, and no .NET needed.
3. The first time, Windows asks whether Wisper may read your notifications. Say yes.
4. Wisper's icon appears by the clock. Closing the window hides it there and it keeps saving. To stop it: right click the icon, **Quit Wisper**.
5. To have it start with Windows: right click the icon, **Start with Windows**.

Windows may warn that the app is from an unknown publisher, because the program is not code signed yet. Choose **More info**, then **Run anyway**.

## Build it yourself

Needs Windows 10 (19041) or later and the .NET 10 SDK.

```
dotnet run --project src/Wisper
```

Self-contained single file, as the release build makes it:

```
dotnet publish src/Wisper/Wisper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## How it works

Wisper uses the Windows notification listener (`UserNotificationListener`). Once you allow it, Windows lists the notifications in its notification center; Wisper checks that list every 1.5 seconds and saves each new one to a local SQLite file. Apps that turn off "Show in notification center" cannot be seen.

## License

MIT. See [LICENSE](LICENSE).
