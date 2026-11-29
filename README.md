# Mouse Follower

A tiny Windows tray app for screen sharing with several monitors. It makes a window called **Mouse Follower** that always shows whichever monitor your mouse is on. Share that window in Discord, and the stream follows you from screen to screen.

- One `.exe`, nothing to install (uses .NET Framework 4.8, already on Windows 10/11).
- The window is parked off-screen, so you never see it.
- Different resolutions and display scaling are handled; screens that don't match the output shape get black bars.

## Use it

1. Download `MouseFollower.exe` (Releases page, or the **Actions** tab → latest run → *Artifacts*).
2. Run it. A blue monitor icon appears in the system tray (it may be in the `^` overflow).
3. In Discord, click **Share Your Screen** → **Applications** and pick **Mouse Follower**.

Double-click the tray icon to pause (freezes the picture, handy for typing a password). Right-click for settings.

## Tray settings

| Setting | What it does |
|---|---|
| Pause | Freezes the shared picture until you unpause. |
| Show mouse cursor | Draws your cursor into the stream. |
| Resolution | Size of the shared window. Match what your Discord plan streams (720p without Nitro). |
| Frame rate | 15 / 30 / 60. Higher costs more CPU. |
| Switch delay | How long the mouse must stay on a new screen before the stream switches. Stops flicker when you cross a screen. |
| Window → Hidden off-screen | Default. Window lives just past the edge of your desktop. |
| Window → Behind other windows | Fallback. Sits on your main screen behind everything and ignores clicks. |
| Window → Visible | For testing. You'll see the mirror (and a "hall of mirrors" when it shows its own screen; that's expected). |
| Window → Show in taskbar | On by default so Discord definitely lists it. Try turning it off; if Discord still lists the window, leave it off. |
| Start with Windows | Launches quietly at sign-in. |

Settings are saved in `%APPDATA%\MouseFollower\settings.ini`.

## Troubleshooting

- **Not in Discord's list:** turn on *Window → Show in taskbar*, then reopen Discord's share picker. Quick check: if "Mouse Follower" shows up in Alt+Tab, Discord should be able to list it.
- **Discord shows black:** switch *Window* to *Behind other windows*.
- **Laggy:** lower the frame rate or resolution.
- **Fullscreen games** in exclusive fullscreen may show black; use borderless/windowed mode.

## Build from source

```
dotnet build MouseFollower.csproj -c Release
```

Output: `bin/Release/net48/MouseFollower.exe`. GitHub Actions builds it on every push.
