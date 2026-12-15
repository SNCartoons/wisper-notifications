# Wisper

**A notification history for Windows.**

Windows forgets popup notifications as soon as they fade. If you step away and hear a few pings from Discord or Slack, there is no way to go back and see who they were from. Wisper sits quietly by the clock, saves every popup as it arrives, and lets you click through them later.

![Wisper's main window: New, Read and Archive columns of notification cards, each tinted in its app's colours, with one notification open in the detail panel](docs/wisper-main-window.png)

<sub>The screenshot uses made-up sample notifications from Wisper's demo mode (`Wisper.exe --demo`).</sub>

## Get it

1. Go to the [latest release](https://github.com/SNCartoons/wisper-notifications/releases/latest) and download **`Wisper-win-x64.zip`**.
2. Right click the zip, choose **Extract All**, then **Extract**.
3. Double click **`Wisper.exe`**. Nothing to install, and you do not need .NET.
4. The first time, Windows may ask whether Wisper can read your notifications. Choose **Yes**.

### "Windows protected your PC"

The first time you open it, Windows SmartScreen will probably show a blue box saying "Windows protected your PC". That is because Wisper is not code signed: signing costs money every year, and this is a free hobby app. To open it anyway:

1. Click **More info**.
2. Click **Run anyway**.

You only need to do this once. If you would rather check the code first, it is all in this repository.

## Using it

- **New, Read, Archive.** Every notification becomes a card, newest at the top. Click a card to see everything Wisper saved about it, and it moves from New to Read. **Mark all read** clears the New column in one go.
- **Save for later.** The bookmark button keeps a card marked so you can come back to it.
- **Archive.** The box button moves a card to Archive, out of the way.
- **Delete.** The trash button on Read and Archive cards removes a card for good. **Clear all** empties the Read column. Either way you get a few seconds to **Undo**.
- **Repeats.** If an app sends the same notification again and again, Wisper shows one card with a count (like ×5). Open it to see each time it arrived.
- **Filter.** The chips across the top show one app at a time. Click **All** to see everything again.
- **Mute an app.** To stop seeing an app's notifications, right click its chip or one of its cards and choose **Mute**, or open a card and click **Mute**. To bring it back, click the grey **Muted** chip, or right click the tray icon and open **Muted apps**, then choose **Unmute**.

## Quitting, and starting with Windows

Closing the window does not stop Wisper. It keeps running by the clock (in the tray, sometimes behind the **^** arrow) so it can keep catching notifications.

- **To quit:** right click the Wisper icon by the clock and choose **Quit Wisper**.
- **To start it with Windows:** right click the icon and tick **Start with Windows**. Untick it to stop.

## Privacy

- Wisper only saves what the popup itself showed: the app, the text lines and the time. It never logs into your apps, never reads your chats and never records sound.
- Everything stays on your PC. Wisper sends nothing anywhere: no account, no tracking, no internet connection at all.
- Your notifications are saved in one file in this folder:
  `%LOCALAPPDATA%\Wisper`
  (paste that into File Explorer's address bar to open it).

## Removing it completely

1. If **Start with Windows** is on, right click the tray icon and untick it.
2. Right click the tray icon and choose **Quit Wisper**.
3. Delete the folder you unzipped Wisper into.
4. Delete your saved notifications: paste `%LOCALAPPDATA%\Wisper` into File Explorer's address bar, go up one level, and delete the **Wisper** folder.

## Known limits

- Windows 10 (version 2004 or later) and Windows 11 only.
- Wisper can only save what an app puts in its popup. Slack, for example, shows who sent a message but not which channel it was in.
- Apps that draw their own popups instead of using Windows notifications are not caught. Neither are apps whose notifications are turned off in Windows settings.
- Each PC keeps its own history. Wisper does not sync between computers.

## For developers

Built with C# on .NET 10 and WPF. Needs Windows 10 (19041) or later and the .NET 10 SDK.

```
dotnet run --project src/Wisper
```

- `--demo` starts with made-up notifications and never opens your real ones.
- `--demo --snapshot docs/wisper-main-window.png` saves the screenshot above, then exits.

Releases are built by GitHub Actions: pushing a tag like `v1.0.1` builds a self-contained `Wisper.exe` and publishes it as a Release. Notes for a release go in `release-notes/<tag>.md`; without one, GitHub writes them from the commits.

Wisper reads notifications through the Windows notification listener (`UserNotificationListener`), checking every 1.5 seconds, and saves them to a local SQLite file.

## License

MIT. See [LICENSE](LICENSE).
