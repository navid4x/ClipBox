<div align="center">

# ClipBox

**Clipboard history for Windows, with a built-in web page so your phone can share it.**

[⬇ Download the latest release](../../releases/latest) · [فارسی](README-FA.md)

</div>

ClipBox lives in the system tray. Press a hotkey and a small popup shows everything you copied recently: click an item and it is pasted straight into the app you were using. The same history is served as a web page on your local network, so a phone or another computer can send text to your PC, read your history and transfer files — no cables, no accounts, no cloud.

## Features

- **History of text and images** — duplicates move to the top instead of piling up; pin items to keep them at the top.
- **One-click paste** — clicking an item (or pressing `1`–`9`) copies it and pastes it into the previously active window.
- **File sharing** — the *Files* tab shares any file up to 100 MB and copies a download link to your clipboard. Shared files can also be pasted into Explorer like normal copied files.
- **Phone / browser access** — open `http://<your-pc-ip>:5178` from any device on the same network to see the history, send text to the PC clipboard, upload and download files.
- **Light and dark theme** — switch with the sun/moon button in the title bar; the choice is remembered.
- **Tray app** — single instance, optional start with Windows (hidden), pause capture at any time.
- **Local only** — everything is stored on your PC in `%AppData%\ClipBox`.

## Install

1. Install the **[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)** (x64), or run:
   ```powershell
   winget install Microsoft.DotNet.DesktopRuntime.10
   ```
2. Download `ClipBox-v…-win-x64.zip` from the **[Releases](../../releases)** page and unzip it somewhere permanent (for example `C:\Tools\ClipBox`).
3. Run `ClipBox.exe`. Keep `icon.ico` in the same folder — it is the tray icon.
4. When Windows Firewall asks, allow ClipBox on **Private networks** if you want to use it from your phone. Local use works without it.

Requirements: Windows 11, x64.

### Make Win+V open ClipBox (optional)

Windows reserves `Win+V` for its own clipboard history, so ClipBox can only use it after you release it. `Ctrl+Shift+V` always works without any setup.

```powershell
powershell -ExecutionPolicy Bypass -File .\Enable-WinV.ps1
```

Then sign out of Windows and sign in again. To undo it, run `Restore-WinV.ps1` the same way. Both scripts only change a per-user registry value (`DisabledHotkeys`) and need no administrator rights.

## Using ClipBox

### Shortcuts

| Action | Shortcut |
| --- | --- |
| Open / close the popup | `Win+V` (after the setup above) or `Ctrl+Shift+V` |
| Copy and paste item *N* (top of the list is 1) | `1` – `9` (also on the numpad) |
| Hide the popup | `Esc` (ignored while the window is pinned) |
| Copy and paste an item | Click it |

The popup opens in the bottom-right corner of the monitor you were working on and hides itself when it loses focus.

### Title bar

| Button | What it does |
| --- | --- |
| ☀ / ☾ | Switch between light and dark theme. The icon shows the mode you will switch **to**. |
| 📌 | Pin the window: it stays on top and no longer hides when it loses focus. |
| 📱 | Show the address to open on your phone, with a *Copy Link* button. |
| 🗑 | Clear everything — history, pinned items and shared files. Asks for confirmation. |
| ✕ | Hide to the tray (and unpin). ClipBox keeps running. |

Each item also has buttons to pin it, download it (images and files) and delete it.

### Tray icon

Left-click opens the popup. Right-click shows:

- **Open ClipBox**
- **Pause clipboard capture** — nothing you copy is recorded while this is checked. Use it before copying passwords.
- **Start with Windows** — launches ClipBox hidden in the tray at sign-in.
- **Exit**

## Using it from your phone

1. Make sure the phone and the PC are on the same Wi-Fi / network.
2. Click the 📱 button in ClipBox and open the address it shows (for example `http://192.168.1.20:5178`) in the phone's browser. Most mobile browsers let you add the page to the home screen as a shortcut.
3. From there you can browse and search the history, tap a text item to copy it to the **phone's** clipboard (tapping an image downloads it), send text to the **PC** clipboard, upload files to the PC and download files from it.

The page refreshes itself every few seconds. It loads Tailwind CSS and the Inter font from public CDNs, so the phone needs internet access for the page to look right. Some mobile browsers only allow copying to the phone's clipboard from secure (HTTPS) pages, so "copy" may not work over plain `http://`.

If the phone cannot connect, check that both devices are on the same network, that the firewall rule allows ClipBox on your current network profile, and that nothing else uses the port (ClipBox shows an error dialog when the port is taken).

## Security and privacy

> **The web page has no login.** Anyone who can reach the PC's IP and port can read your clipboard history, send text, upload and download files, and clear everything. Share links are plain direct-download links.

- ClipBox listens on **all network interfaces**, over plain HTTP. Use it only on networks you trust, allow the firewall rule for **Private** networks only, and never forward the port to the internet.
- Anything you copy is recorded — including passwords from a password manager. Use *Pause clipboard capture* before copying secrets, and delete items you don't want kept.
- History, images and shared files are stored **unencrypted** in `%AppData%\ClipBox`.

## Configuration and data

Everything lives in `%AppData%\ClipBox`:

| Path | Contents |
| --- | --- |
| `clips.json` | History and item metadata |
| `config.json` | Settings (below) |
| `img\` | Clipboard images (PNG) |
| `files\` | Shared files |
| `paste\` | Temporary copies used when pasting shared files; removed with the item |

`config.json` (edit it while ClipBox is **not** running):

```json
{
  "port": 5178,
  "publicUrl": "",
  "theme": "dark"
}
```

| Field | Meaning |
| --- | --- |
| `port` | Web page port, 1024–65535. Anything else resets to `5178`. |
| `publicUrl` | Optional base address used when building share links, e.g. if you reach the PC through a tunnel or reverse proxy. Empty = `http://<local-ip>:<port>`. |
| `theme` | `dark` or `light`. Written when you press the theme button. |

Limits: text longer than 100 000 characters is ignored, files and uploads are limited to 100 MB, and the popup lists the 60 newest items per tab. Old items are **not** deleted automatically — delete them or use *Clear all* to free space. Only text and images are captured from the clipboard (copied files are not).

<details>
<summary><b>HTTP API</b> (what the web page uses — handy for scripts)</summary>

<br>

| Method | Path | Description |
| --- | --- | --- |
| `GET` | `/` | The web page |
| `GET` | `/api/items` | All items as JSON, pinned first, newest first |
| `GET` | `/api/download?id=<id>` | Download a shared file |
| `GET` | `/api/img?id=<id>` | An image item as PNG |
| `POST` | `/api/add` | Body `{"text":"…"}` — put text on the PC clipboard and into history |
| `POST` | `/api/copy` | Body `{"id":"…"}` — put an existing item on the PC clipboard |
| `POST` | `/api/pin` | Body `{"id":"…"}` — toggle pin |
| `POST` | `/api/delete` | Body `{"id":"…"}` — delete an item |
| `POST` | `/api/clear` | Delete everything |
| `POST` | `/api/upload?name=<file>&mime=<type>` | Raw file bytes as the body, up to 100 MB |

JSON request bodies are limited to 1 MB.

```powershell
curl.exe -X POST http://192.168.1.20:5178/api/add -d "{\"text\":\"hello from a script\"}"
```

</details>

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
git clone <this repository>
cd <this repository>
dotnet build ClipBox.WPF.sln -c Release
dotnet run --project ClipBox -c Release
```

The executable is written to `ClipBox\bin\Release\net10.0-windows\ClipBox.exe`.

### Project layout

```text
ClipBox.WPF.sln
README.md · README-FA.md
.github/workflows/release.yml   build + GitHub Release
ClipBox/
├─ ClipBox.WPF.csproj
├─ App.xaml(.cs)           resources, light/dark ThemeManager, single-instance start-up
├─ MainWindow.xaml(.cs)    popup UI, clipboard capture, tray icon, hotkeys, embedded web server
├─ AppDialog.xaml(.cs)     themed confirm / error dialogs
├─ IpWindow.xaml(.cs)      "Connect phone" window
├─ ui.html                 web page served to phones and browsers (embedded resource)
├─ icon.ico, icon.png      tray and web icons
└─ Enable-WinV.ps1, Restore-WinV.ps1
```

## Releases

A GitHub Actions workflow builds a single-file `win-x64` executable and publishes a release automatically:

- Every push to `main` / `master` that changes something under `ClipBox/` (or the solution or the workflow) creates a release tagged `v<base>.<run number>`, for example `v2.1.7`, with a zip of `ClipBox.exe`, `icon.ico` and the two scripts. Changes that only touch the README do not trigger it.
- You can also start it by hand from the **Actions** tab (*Build and release* → *Run workflow*).
- The base version, the branch list and the `SELF_CONTAINED` switch are at the top of [`.github/workflows/release.yml`](.github/workflows/release.yml). With `SELF_CONTAINED: 'true'` the zip is larger (about 70 MB) but runs without the .NET runtime installed.

To build the same package locally:

```powershell
dotnet publish ClipBox/ClipBox.WPF.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
Copy-Item ClipBox\icon.ico, ClipBox\*.ps1 publish\
```

## Troubleshooting

| Problem | What to try |
| --- | --- |
| No tray icon | `icon.ico` must be in the same folder as `ClipBox.exe`. Check the hidden-icons arrow in the taskbar. |
| `Win+V` does nothing | Run `Enable-WinV.ps1`, then sign out and in. `Ctrl+Shift+V` works without it. |
| "Web sharing is unavailable" | Another program uses the port. Change `port` in `config.json` and restart ClipBox. |
| Phone cannot connect | Same network? Firewall allows ClipBox on this network profile? Is the address from the 📱 window the PC's current IP? |
| Nothing is being recorded | *Pause clipboard capture* may be checked in the tray menu. Only text and images are recorded. |
| ClipBox won't start a second time | It is already running — look in the tray. Only one instance is allowed. |
