# PixelGrab guide

[English](GUIDE.md) · [繁體中文](GUIDE.zh-TW.md) · [日本語](GUIDE.ja.md) · [Home](README.md)

## Take your first screenshot

1. [Download the Windows 11 x64 ZIP](https://github.com/mp678922/PixelGrab/releases/latest). Extract the whole folder and run **PixelGrab.exe**. Choose **Try first** to leave startup and Print Screen unchanged.
2. Press **Ctrl + Shift + A**. Drag around the area and release.
3. Press **Ctrl + V** in your chat or document. Missed the notification? **Ctrl + Shift + X** brings back history.

| I want to… | Quickest route |
|---|---|
| [Use Print Screen](#keys) | Settings → General → Print Screen settings |
| [Capture a screen or window](#area) | Press the shortcut again or middle-click before dragging |
| [Find or save a shot](#history) | Ctrl + Shift + X → select a thumbnail → Ctrl + S |
| [Draw or hide details](#edit) | Hold Ctrl as you release the mouse |
| [Pin a reference or copy text](#preview) | Use the pin or T on the preview |
| [Record a GIF](#gif) | Alt + Print Screen → drag → press again to stop |
| [Save every shot](#settings) | Settings → Capture → Auto-save |

<a id="keys"></a>
## Set up Print Screen

Open **Settings → General → Print Screen settings**, enable **Capture with PixelGrab** and select **Region**. Switch to another app and press Print Screen. To keep it available after sign-in, enable startup under General.

Turn the option off to give the key back. Quitting releases it until the next launch. Win + Shift + S stays available.

**No response?** Use **Test shortcut**, switch apps and press Print Screen alone within 30 seconds. Try Fn + PrtSc on a laptop. You can keep using Ctrl + Shift + A.

<a id="area"></a>
## Capture the right area

- **Region** — Hold Space while dragging to move the selection. Esc cancels.
- **Current screen** — Start a region capture, move the pointer to the screen you want and press the same shortcut again.
- **Window** — Middle-click the window before dragging. Press R instead to reuse the previous region when prompted.
- **Long page** — Choose **⋯ → Scroll**. Exclude fixed headers and scrollbars. Scroll less than half a page at a time, pause, then click **Done** when finished.

<a id="history"></a>
## Find, save and share

Click the notification image to select that shot. Click **Edit** to draw on it. Or open history with **Ctrl + Shift + X** and click a thumbnail. Press **Ctrl + C** to copy, **Ctrl + S** to save or drag the thumbnail into another app.

The last 10 screenshots stay on your PC across restarts. Save important shots separately. Ctrl-click two images to compare or select several to join them in order.

<a id="edit"></a>
## Annotate or hide sensitive details

Hold Ctrl as you release a region or double-click a thumbnail. Pick an arrow or number to show a step. Click to add text, drag to move it and double-click to edit.

For sensitive content, choose **Settings → Capture → Redact** before capture. Cover details with a solid mask and inspect the result before selecting **Finish**. This keeps the original out of the normal clipboard and history flow until you confirm.

<a id="preview"></a>
## Pin images and extract text

- **Pin** — Hold Alt as you release or click the preview pin. Drag to move, scroll to resize and double-click to reset. Esc closes the pin.
- **Text** — Select a still image and hover over **T**. Click a highlighted block to copy it. If no T appears, check your Windows OCR language packs.
- **Colors** — Choose **⋯ → Color picker**. Use the arrow keys to fine-tune, then Enter to copy. Hold Shift to collect several colors.

<a id="gif"></a>
## Record and trim a GIF

1. Press **Alt + Print Screen** or choose **⋯ → Record GIF**. Release the mouse to start. A red border marks the recording area.
2. Press the shortcut again or **Stop** to save. Esc discards the recording.
3. Choose **Edit GIF**, drag over the timeline and click **Keep selection**.
4. Select **Export GIF** and save a new file. Use **Estimate** to check the size before sharing.

**Ctrl + Alt + Print Screen** repeats the same area. Check General for your actual keys if another app uses these shortcuts.

<a id="settings"></a>
## Customize and troubleshoot

- **Auto-save** — In Settings → Capture, choose a mode, select Auto-save and check the folder. Each mode has its own output options. Use Edit first to review before copying.
- **Focus** — Choose Notification to keep typing in your app or Focus history to act on the shot immediately.
- **Language** — Settings → General → Language follows Windows by default, with English as the fallback. Reopen existing tools after switching.
- **Missing window** — Click the tray icon to restore history. Right-click for settings or to quit.
- **Updates** — Settings → General → About PixelGrab → Check now. Versions before 0.86 need one manual ZIP upgrade.
- **Privacy** — History and settings are stored locally in `%LOCALAPPDATA%\PixelGrab` without extra encryption. Clipboard sync may copy data to other devices. Private mode hides notification details.
