# dsh-screenshot

A Windows screenshot plugin for the [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness) Web UI.

A small **outline-only open-scissors** button sits beside the model picker in the composer. Clicking it opens a
"Capture mode" menu — **Keep current window** or **Hide current window**. Pick one, drag a region over the frozen
screen, annotate it much like WeChat's screenshot tool (rectangles, ellipses for circling things, arrows, a freehand
pen and text), drag finished shapes or text to reposition them, confirm, and the edited PNG **lands automatically in the composer draft as a pending attachment**.
Nothing is sent until you submit the message.

English | [中文](README.zh-CN.md)

> **Platform:** Windows 10/11 only. Capture, the selection veil and annotation are driven by Windows PowerShell 5.1
> with GDI+ / WinForms.

## Features

- **Two capture modes, offered on every click**
  - **Keep current window** — leaves the DSH window in the frame, so you can capture the conversation itself or a
    view that needs the surrounding UI for context.
  - **Hide current window (default)** — temporarily hides DSH while you capture the desktop or other windows behind
    it, then brings the window back automatically.
  - The mode ticked in the menu is the one used last; the choice is remembered locally. Picking a row applies to
    that capture immediately.
- **WeChat-style basic annotation**
  - Tools: rectangle, ellipse (circles/ovals for marking things), arrow, freehand pen, text `T`, and move `✥`.
  - Move: pick `✥`, then drag any finished shape, freehand stroke or text label inside the selection to place it somewhere else. Rectangles, ellipses, arrows, pen strokes and text all move; a drag is clamped to the selection boundary.
  - Colours: red (default), amber, green, blue and white — five in total; new marks use the current colour.
  - Undo: the ↶ toolbar button or `Ctrl+Z`, removing the most recent mark (text included).
  - The region's `width × height` is shown live at its top-left; the toolbar docks below (or above) the selection and
    is clamped so it never leaves the screen.
- **Automatic hand-off to the chat box**
  - Confirming produces an annotated PNG named `screenshot-YYYYMMDD-HHmmss.png` and places it as a pending attachment
    in the current composer draft, riding the same upload/preview path as a dropped image.
  - It is never sent automatically. Add your question and submit when ready. If the composer is not accepting
    attachments right now (for example while a reply is generating), no draft appears.
- **Safety nets**
  - Cancelling, pressing `Esc`, right-clicking or timing out leaves the selection and restores the window (only
    Hide mode hides it in the first place).
  - The native helper restores the window in a `finally` block; on a timeout or abnormal exit the Host also calls
    the independent `restore.ps1` with the recorded window handle.
  - On failure the button turns red and shows an error bubble for about six seconds; an old image is never passed
    off as a new capture.

## Usage

1. Open any conversation and click the **outline open-scissors button** at the bottom-right of the composer, just left of the
   model selector.
2. In the small card that opens, choose:
   - **Keep current window** — capture the current picture with the DSH window included;
   - **Hide current window** — DSH steps aside and leaves the desktop and other apps visible.
3. The screen freezes under a dark veil with the hint `拖动鼠标选择截图区域 · Esc 取消 · 右键取消`
   ("drag to choose a capture region · Esc to cancel · right-click to cancel").
4. Hold the left mouse button and drag a rectangle, then release. The selection stays in place, enters edit mode and
   shows its size at the top-left along with the annotation toolbar.
5. Annotate:
   - Click **▭ / ◯ / ↗ / ✎ / T / ✥** to switch between rectangle, ellipse, arrow, freehand pen, text and move;
   - Click a swatch to pick the ink colour;
   - With `T` active, click inside the selection and type inline. `Enter` (or clicking elsewhere) commits that piece of
     text, after which you can add another; empty text is discarded.
   - Made a mistake? Press `Ctrl+Z` or click ↶ to undo the last mark.
   - To reposition something already drawn, pick `✥` and drag the shape, stroke or text label inside the selection (the cursor turns into a four-way move pointer over a hit). The selected mark shows a dashed outline while editing; that outline is never baked into the exported PNG.
6. Click **✓** or press `Enter` to finish and produce the image. Click **✕**, press `Esc`, or right-click to cancel.
   - While typing, `Enter` first commits the text and `Esc` first abandons it; a second press confirms/cancels the
     whole screenshot.
7. In Hide mode the DSH window returns to the foreground automatically; in Keep mode it never left. The thumbnail
   appears in the composer — add your question and send.

## Requirements

- Windows 10 or 11
- A DeepSeek Harness installation with the Web UI, **0.4.0-rc.2 or later within the 0.4.x line** (the desktop app or
  `dsh web`; `package.json` declares `engines.dsh: ^0.4.0-rc.2`, verified in the real Windows desktop DSH 0.4.0-rc.2 interface)
- `pnpm` on `PATH` when installing through the DSH plugin manager (the installer uses it internally)
- No npm dependencies and no build step in the plugin; it runs on the built-in Windows PowerShell 5.1

## Install

The `main` branch of this repository is the installable source (`package.json` version `0.5.0`, package name
`@local/dsh-screenshot`). Clone it, then install that directory from a DSH session:

```powershell
git clone https://github.com/EAMZ3K/dsh-screenshot.git
```

```
plugin_manager install_bundle  target=<absolute path to the cloned dsh-screenshot directory>
```

If it is already installed and only the source changed, reload the bundle:

```
plugin_manager set_plugin  target="include:dsh-screenshot"  enabled=true
```

Host-entry edits need that reload; for Client-entry edits (`client.js`) DSH's HMR hot-reloads during development, and
a page refresh picks up anything it did not. The installer links the package into the current profile and enables the
`include:dsh-screenshot` bundle. Nothing in DSH itself or its `app.asar` needs patching.

## How it works

| Half | File | Job |
|---|---|---|
| Host | `index.js` | Registers `POST /dsh-screenshot/snip` through `webServer` (`application/json`, 8 KB body limit); spawns the PowerShell helper with `hide` taken from the request; validates the helper result and replies `{ ok, dataUrl, width, height, bytes }`; manages temp files, timeout and recovery |
| Client | `client.js` | Injects a 24 px outline open-scissors button into `conversation.input.right`; opens a portal menu on click; remembers the last mode; calls the Host; decodes the PNG into a `File` and hands it to the attachment surface via a `DataTransfer` + `drop` event |
| Native | `scripts/snip.ps1` + `scripts/DshShot.cs` | Finds the target window by title, hides it when asked and records its handle; grabs and freezes the whole virtual screen; a borderless topmost WinForms veil handles drag-selection, live dimensions, the toolbar, annotation and compositing; writes the PNG on confirm and restores the window in `finally` |
| Safety net | `scripts/restore.ps1` | Shows the recorded window again if the helper times out or exits abnormally and the Host has to restore it |
| Self-test | `scripts/selftest-annotations.ps1` | Headless annotation test that loads `DshShot.cs` and drives selection and marks through real window messages |

Design decisions worth knowing:

- **Our own overlay rather than the system snipping tool.** No `ms-screenclip:` / AppX registration or activation
  restrictions; the toolbar, inline text and WeChat-like instant editing stay under the plugin's control.
- **A `drop` event instead of a private composer API.** The attachment surface installs a document-level drop target,
  so dispatching a synthetic `DragEvent` carrying a PNG in a `DataTransfer` rides exactly the same upload and preview
  pipeline as a real drag-and-drop.
- **Windows are located by title.** The client sends `document.title`; the helper looks for a top-level window whose
  caption contains it, skips console processes and only falls back to the foreground window if nothing matches. After
  hiding it checks `IsWindowVisible` and errors out instead of handing back a screenshot of your own chat. Restores
  only touch the handle the helper recorded.
- **Annotations are composited natively.** Marks live in the overlay's selection coordinates and are drawn onto the
  crop before the PNG is written; the browser receives finished pixels only — no canvas layer to keep in sync and no
  chance of annotations drifting from the image.
- **The whole path uses DSH's own web server.** The route registers through `webServer`, inheriting DSH's connection
  authentication and same-origin protection; it no longer depends on the old internal `connection.requestRejection`.

## Development and verification

No build step and no npm dependencies. Syntax checks only:

```powershell
node --check index.js
node --check client.js
```

Drive the whole native chain without touching the mouse — hide (or pass `-HideWindow 0` to keep the window), capture a
fixed region, save and restore:

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass `
  -File scripts\snip.ps1 -OutPath "$env:TEMP\shot.png" `
  -AutoSelect '100,100,800,450' -TitleFragment 'DeepSeek Harness' -TimeoutSeconds 20 -HideWindow 0
```

Expected: a single `{"ok":true,...,"width":800,"height":450}` line; drop `-HideWindow 0` and the window also returns
to the screen when it finishes.

The annotation stage has its own headless test. It loads the real `DshShot.Selector`, drags a selection with real
window messages, draws a rectangle, ellipse, arrow and multi-segment freehand stroke, types text in red, blue and
white (committing with Enter and by clicking away), undoes one stroke, switches to the Move tool and drags a
rectangle, ellipse, arrow, freehand stroke and text one by one, checks that clicking text inside another shape hits
the text first, and checks that dragging the ellipse far outside clamps it to the selection. It then clicks the ✓
button and asserts the composited crop contains pixels of all five colours and none of the undone stroke:

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass `
  -File scripts\selftest-annotations.ps1
```

Expected tail: `SELFTEST OK`. The overlay flashes across the screen for a few seconds while it runs.

Note: native tests that control other processes' windows should run outside the DSH tool sandbox; the plugin's own
helper is spawned by the DSH Host process as an ordinary child.

## Known limitations

- Windows only; captures the virtual screen as one surface (multi-monitor selections work, but different per-monitor
  DPIs are flattened onto one coordinate plane).
- Deliberately basic annotation only: rectangle, ellipse, arrow, pen, text, five colours, undo and dragging existing
  annotations to reposition them (resize/rotate are not included yet). **No OCR / text recognition**, and no mosaic,
  blur, scrolling capture or stroke replay.
- The picture is frozen the moment the selection stage opens; changes on screen while dragging or annotating are not
  included.
- One capture at a time; the button is disabled during a capture until it is confirmed, cancelled or times out.
- The finished attachment relies on the current composer's attachment surface. If the UI is busy and not accepting
  attachments, no draft may appear.
- No system clipboard copy, no global hotkey, and no click-a-window capture mode.
- Installable only as a DSH bundle directory, not as a stand-alone npm package.

## Troubleshooting

| Symptom | Meaning |
|---|---|
| The button turns red with a red error bubble | Host-side failure: the helper could not hide the target window, native compilation failed, or it returned an unexpected result |
| Selection finished but no new thumbnail appears | Usually a successful capture while the composer was not accepting attachments, or the conversation/composer changed; try again shortly |
| Window did not come back after cancelling | Should not happen: the helper restores in `finally` and the Host also calls `restore.ps1` on timeout/failure. If it does, keep the DSH log for diagnosis |
| Clicking the menu seems to do nothing | Make sure no other full-screen exclusive app covers the DSH window; `Esc` or clicking elsewhere closes the menu |

## License

[MIT](LICENSE)

This project continues from an early version of [arun13144234/dsh-screenshot](https://github.com/arun13144234/dsh-screenshot);
the original MIT license and copyright notice are retained. Thanks to the original author for the early implementation.
