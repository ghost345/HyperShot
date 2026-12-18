# HyperShot

LightShot-style screenshots with **offline text recognition** (PaddleOCR and the built-in Windows 10/11 engine `Windows.Media.Ocr`), reverse image search and region video recording.

## Install

Download **HyperShot-Setup-x.y.z.exe** from [Releases](https://github.com/ghost345/HyperShot/releases) and run it. It installs HyperShot for the current user (no administrator rights needed; the first page also offers an install for all users), adds it to the Start menu, can start it with Windows, and registers an uninstaller in "Apps". Everything is included: the recognition models, ONNX Runtime and the Visual C++ runtime it needs. Settings in `%APPDATA%\HyperShot` survive updates.

### Making a release

The setup file is built on Windows by GitHub Actions (`.github/workflows/installer.yml`, script `installer/HyperShot.iss`, Inno Setup 6):

- Actions → **Installer** → **Run workflow**, enter a version such as `1.0.0` → a Release `v1.0.0` with the setup file appears under Releases. Pushing a tag `v1.0.0` does the same.
- Every push to `main` and every pull request also builds the setup file; it is attached to the run under **Artifacts** for testing.

## Build from source (about 5 seconds)

1. Unpack the source into a permanent folder, for example `C:\Tools\HyperShot`.
2. Run `build.bat`. It builds `HyperShot.exe` with the compiler that already ships with Windows (.NET Framework 4.x), so nothing needs to be installed, and starts the program.
3. If the build fails, look at `build.log`.

After that, just run `HyperShot.exe`. Autostart can be turned on in the tray menu.

## Hotkeys

| Key | Action |
|---|---|
| **PrtScr** | Capture a region with the toolbar |
| **Ctrl+PrtScr** | Select → the text is recognised, copied in full and shown right over the screenshot |
| **Shift+PrtScr** | Record a video of a region (press again to stop) |
| Left click on the tray icon | Capture a region |

In screenshot mode:

| | |
|---|---|
| **Ctrl+T** / "Text" button | Recognise text: it appears over the screenshot and is copied at once |
| **Ctrl+F** / magnifier | Search by image: Google Lens, Yandex, Bing, TinEye |
| **Ctrl+C**, **Enter**, double click | Copy the image |
| **Ctrl+S** | Save (PNG / JPG / BMP) |
| **Ctrl+R** / camera button | Record a video of the selected region |
| **P L A R E M T** | Pen, line, arrow, rectangle, ellipse, highlighter, text |
| **B** | Hide: blur, pixelate, black bar or frosted glass over a rectangle; the mouse wheel switches the effect |
| **C** | Colour |
| Mouse wheel | Line thickness / text size |
| **Shift** while drawing | Line/arrow/highlighter in 45° steps or horizontal/vertical, square, circle; the pen draws a straight horizontal or vertical line from the point where Shift was pressed |
| **Ctrl+Z** | Undo |
| **Esc** / right click | Drop the tool / close |

With no tool selected, the frame can be moved and resized by its handles. While selecting, or when resizing by a corner, **Shift** keeps the region square and **Ctrl** rounds the sides to multiples of 10, or to a power of two when that is closer (254 → 256, 247 → 250). Markup that sticks out of the frame is shown semi-transparent and is not included in the screenshot.

### Editing markup

| | |
|---|---|
| Click a shape (with no tool; **Esc** drops the tool) | Select the shape and drag it right away |
| Circles at the ends of a line or arrow | Drag the start and end; **Shift** for 45° steps |
| Middle circle of a line or arrow | Bend it into a smooth curve; **Shift** bends it symmetrically; drag back to straighten |
| Circles at the corners of a rectangle, ellipse or hidden area | Resize; **Shift** for square / circle |
| Mouse wheel over a selected hidden area | Switch its effect |
| Circles on a pen stroke | Drag a point; the neighbouring parts follow smoothly |
| Text: the frame / the circle above it | Drag the text / rotate it around its centre (**Shift** for 15° steps); works while typing too |
| Colour / mouse wheel with a shape selected | Recolour the shape / change its thickness |
| **Delete** / **Backspace** | Delete the selected shape |
| **Ctrl+Z** | Undoes both drawing and edits |

The highlighter always draws a straight stroke. A shape you have just drawn (line, arrow, rectangle, ellipse, hidden area, pen or highlighter stroke) shows its circles at once, so it can be adjusted without switching tools. A new pen stroke starts when you press away from the circles.

## Video recording

Like the Snipping Tool: select a region, press "Record", stop, get an MP4.

1. **Shift+PrtScr** (or tray menu → "Record region video", or the camera button on the screenshot toolbar, **Ctrl+R**).
2. Select the region; the frame can be moved and resized by its handles. The buttons next to "Record" turn sound on or off: the speaker is system sound (what the speakers play, **S**), the microphone is **M**. The choice is remembered. Then press **Enter**, double click or the "Record" button.
3. Recording starts after 3 seconds. The region gets a red frame, with a bar below it: time, pause, "Stop", bin (discard the recording). The bar can be dragged.
4. To stop: "Stop", **Shift+PrtScr** again, or a click on the tray icon.

The video is saved to `Videos\HyperShot\Video_date_time.mp4` and put on the clipboard as a file: **Ctrl+V** pastes it into a chat, an email or a folder. Clicking the notification shows the file in Explorer.

Format: MP4, H.264, 30 fps, with the mouse pointer; quality is set in "Settings → Video → Quality" (automatic is about 6 Mbit/s for 1080p at 30 fps, or a fixed 2–40 Mbit/s); AAC 48 kHz stereo sound (silent when sound is off, so that Telegram and other apps treat the file as a video, not a GIF). System sound and the microphone can be recorded together; they are mixed. Encoding uses Media Foundation, which is built into Windows, so nothing has to be downloaded. The frame and the recording bar do not appear in the video. A region larger than 4096×2304 is scaled down to that size.

All of this can be changed in the settings window ("Video" page).

There is no time limit in HyperShot itself. What limits a long recording: free disk space (about 2.7 GB per hour at 6 Mbit/s), the CPU (encoding is done in software), and the MP4 index, which is written when recording stops, so a crash or a power cut before "Stop" loses the file. Recordings over 4 GB have not been tested.

Windows N/KN editions have no Media Foundation: install the Media Feature Pack from the optional features.

## Text over the screenshot

After recognition, every line is redrawn in place with the recognised text, in the colours of the original. There is no separate window.

| | |
|---|---|
| Drag with the mouse | Select a fragment; it is copied at once |
| Double click | Copy one word |
| **Ctrl+A** / **Ctrl+C**, **Enter** | Select all / copy the selection (or everything) |
| **Space** (hold) / eye button | Show the original under the text, to compare; with the eye button on, holding Space shows the text |
| **J** / ¶ button | Join lines into paragraphs when copying |
| **L** / globe | Recognition language (recognises again at once) |
| **T** / globe → "Translate" | Show the translation in place of the text and copy it; **T** again brings the original back |
| **Backspace** / arrow | Back to drawing |
| **Esc** | Clear the selection / close |

## If PrtScr does nothing

In Windows 11 the Snipping Tool takes the PrtScr key by default (HyperShot shows a notice about it at start; clicking it opens the setting). Turn that off here: **Settings → Accessibility → Keyboard → "Use the Print screen key to open screen capture"**. HyperShot picks up the key within a couple of seconds; if not, open "Settings…" and press OK.
Any other keys can be assigned too: tray menu → "Settings…" → "General", click the field and press the combination.

## Settings

Tray menu → **"Settings…"**. Pages: "General" (hotkeys, interface language and theme, autostart), "Screenshots" (where and how to save), "Recognition" (language, engine, translation), "Video" (folder, quality, frames per second, countdown, pointer, sound). Language and theme apply as soon as they are chosen. Everything is stored in the same `settings.ini`; rarely used options (file name patterns, image search engines, the Claude model) are edited there, and there is a link to it at the bottom of the window. Changes made to `settings.ini` by hand are picked up within a couple of seconds.

The tray menu item **"How to use…"** opens a page with all the keys.

## Translation

The recognised text can be translated without leaving HyperShot: choose a service in "Settings → Recognition → Translation" (Google Translate, DeepL or Claude), paste your own API key and pick the target language. Then press **T** in the text view (or use the globe menu). Each paragraph is translated as a whole and laid over the original lines; the translation is copied. Only the text is sent to the service, not the image. For Google an empty key means the Google Cloud Vision key is used (the Cloud Translation API must be enabled for it). Claude uses `claude-opus-5-5` by default (`ClaudeModel=` in `settings.ini`).

## Theme

Toolbars, menus, tooltips and the settings window come in dark and light. By default the theme follows the Windows app theme; to choose it yourself: "Settings → General → Theme" or `Theme=system|dark|light` in `settings.ini`. The tray icon matches the taskbar colour and shows a red dot while recording. The look follows the mock-ups in `docs/design/` (Claude Design); the icons are built from `docs/design/icons/*.svg` into `src/Icons.Data.cs` by `tools/svg2cs.py`.

## Recognition engines

By default two offline engines run, and the best reading is chosen for every word:

- **PaddleOCR (PP-OCRv5)** via ONNX Runtime. This neural network reads small text, code and dark themes noticeably better, and knows the arrows `→ ← ↑ ↓ ⇒`, `~`, `«»`, `—`. It has two models: Russian (Cyrillic and Latin) and English (a second opinion for Latin, run only on lines with Latin letters or digits).
- **The built-in Windows OCR** with all installed languages.

Word-by-word selection also brings look-alike letters to one alphabet (`Windоws` with a Cyrillic "о" → `Windows`), counts votes (a reading that different engines agree on wins) and rejects letter combinations that are impossible in Russian (`ь` after a vowel).

The PaddleOCR files (~30 MB) and ONNX Runtime (`onnxruntime.dll`, ~11 MB) come with the release archive. On every build, `build.bat` checks their checksums and downloads whatever is missing. Sources: the PP-OCRv5 models (Apache-2.0) in the ONNX version from the oar-ocr project on GitHub, and ONNX Runtime 1.20.1 (MIT) from Microsoft's official releases page. The SHA-256 checksum of every file is verified. If the download fails, HyperShot works with the Windows engine only.

To choose the engine: tray menu → "Recognition engine", "Settings → Recognition", or `OcrEngines=auto|paddle|windows|google` in `settings.ini`.

**Online recognition (including handwriting).** In "Settings → Recognition" you can choose **Google Cloud Vision** and paste your own API key (Google Cloud Console → enable the Cloud Vision API → Credentials → API key; there is a free monthly quota, after that it is paid, see https://cloud.google.com/vision/pricing). The selected region is then sent to Google (`DOCUMENT_TEXT_DETECTION`), and the result is shown over the screenshot just like offline results. If there is no key, no network, or Google returns an error, the text is recognised by the offline engines and a pop-up says why. The key is stored only in `%APPDATA%\HyperShot\settings.ini` (`OnlineOcrKey=`).

`onnxruntime.dll` needs the Microsoft Visual C++ Redistributable 2015–2022 (x64). It is usually installed already; otherwise HyperShot says so in the engine menu.

## Interface languages

English, Russian, Ukrainian, German, French, Spanish, Italian, Portuguese (Brazil), Polish, Dutch, Turkish, Chinese (Simplified), Japanese and Korean. By default HyperShot follows the Windows display language (`UiLanguage=auto`) and falls back to English; "Settings → General → Language" picks one, and the installer's language becomes the interface language. The "How to use…" page in the tray menu is in the interface language too.

Strings are written in the code as `L.T("English", "Русский")`; the other languages are `src/lang/<code>.txt`, pairs of lines (English, then the translation) embedded into the exe by `build.bat`. A missing pair shows in English. `python tools/check-lang.py` lists strings that are missing in each file.

Store listing texts in all 14 languages and screenshots: [docs/store/listing.md](docs/store/listing.md); publishing the MSIX package: [docs/store/msix.md](docs/store/msix.md).

## Recognition languages

The OCR languages installed in Windows are used: any of the ~25 languages Windows OCR supports (Latin, Cyrillic, Greek, Arabic, Chinese, Japanese, Korean…), as long as its OCR component is installed. The bundled PaddleOCR models read English and East Slavic Cyrillic only, so they are used only when every Windows OCR language in play is English, Russian, Ukrainian, Belarusian or Bulgarian; with other languages Windows OCR works alone. Chinese and Japanese text is joined without spaces.

The default mode is **"Auto — all languages at once"**: the image is recognised with all installed languages at the same time (up to 4), and the most plausible reading is taken for every word. Readings are rejected if they mix Latin and Cyrillic within one word, have digits inside words (`d11`, `0CR`, `bui1d`), stray symbols or odd casing. Words that look the same in both alphabets (`Все` / `Bce`, `МАХ` / `MAX`) are decided by the neighbouring words. Spaces are restored from the real distances between words, so `( System .dll )` becomes `(System.dll)`.

You can also choose a single language, which is a little faster: in the tray menu, with the globe button over the text, or in `settings.ini` (`OcrLanguage=ru`, `OcrLanguage=ru+en-US`). If a language is missing, run PowerShell as administrator:

```powershell
Add-WindowsCapability -Online -Name "Language.OCR~~~ru-RU~0.0.1.0"
Add-WindowsCapability -Online -Name "Language.OCR~~~en-US~0.0.1.0"
```

**Image preparation:** before recognition the screenshot is converted to greyscale and its contrast is stretched. Dark themes (IDE, terminal, chat) are inverted, because the Windows engine reads dark text on a light background noticeably better. If the image has both light and dark areas, it is read both ways and the best reading is chosen per word.

**Small text:** the first pass measures the letter height. If the text is small, the image is cut into strips along the gaps between lines, and these strips are read again enlarged up to 5×.

The "¶" button (join lines) removes line breaks and hyphens when copying, which is handy for text from PDFs and articles.

## Image search

The screenshot is sent to the upload page of the chosen search engine through your browser. Apart from online recognition and translation (if you turn them on), this is the only feature that needs the internet. The addresses and form fields are in `settings.ini` (the `SearchEngine=` lines). If a search engine changes its form, they can be fixed without rebuilding, and you can add your own search engines.

## Files

- `%APPDATA%\HyperShot\settings.ini`: settings
- `models\`: PaddleOCR models and licences
- `onnxruntime.dll`: ONNX Runtime
- `tools\fetch-models.ps1`: downloads the models (called from build.bat)
- `installer\HyperShot.iss`, `.github\workflows\installer.yml`: the installer and the workflow that builds it
- `src\`: source code (C# 5 + WinForms + WinRT OCR + ONNX Runtime C API)
- `src\res\`: tray icons and the picture for the search page (embedded into the exe)
- `docs\design\`: design spec and SVG icons
- `CHANGES-video.md`: what changed in each version
