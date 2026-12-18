# HyperShot: region video recording and later versions (14.12.2026)

## Version 13 (18.12): interface languages, Store listing
- Store name: **HyperShot OCR** ("HyperShot" is taken in the Store). Only the MSIX package and the Store listing use it; the program, installer and repository stay HyperShot.
- 14 interface languages: English, Russian, Ukrainian, German, French, Spanish, Italian, Portuguese (Brazil), Polish, Dutch, Turkish, Chinese (Simplified), Japanese, Korean. Translations are `src/lang/<code>.txt`, embedded by `build.bat`; `tools/check-lang.py` checks them.
- `UiLanguage=auto` (new default) follows the Windows display language. The installer offers all of these languages that its Inno Setup version ships, and English on a non-English Windows keeps the Windows language.
- "How to use…" is translated and has a new "Recognition languages" section.
- Recognition with non-English, non-Cyrillic Windows OCR languages: PaddleOCR (English and Cyrillic models only) no longer takes part, so it cannot out-vote the right reading ("Grofe" for "Größe"); Chinese and Japanese characters are no longer separated by spaces.
- The tray-menu translate item reads "Translate → German (DeepL)" instead of a lower-cased language name.
- Store listing in 14 languages and 4K screenshots (English and Russian): `docs/store/`.
- MSIX package for the Microsoft Store: `installer/msix/` (manifest, tiles), `tools/make-msix.ps1`, built and test-installed by the Installer workflow; upload steps in `docs/store/msix.md`. In the package, settings live in the package's LocalState folder (copied once from `%APPDATA%\HyperShot`), temporary pages in its TempState, and autostart is the package startup task (`src/Package.cs`).
- Checked on Linux: compilation, all 14 language files complete, overlay, text view, video bar and help page rendered in English, Russian, German and Japanese. Not checked on Windows: the new languages in the real app, recognition in German or Japanese, the installer with the new languages.

## Version 12 (15.12): videos are not GIFs in Telegram
- Every recording now has a sound track; when sound is off it is silent. Telegram (and some other apps) treat an MP4 without sound as a GIF animation: looped, muted, without player controls.
- Checked on Linux: compilation. Not checked on Windows: a recording with sound off, uploaded to Telegram.

## Version 11 (15.12): fixes after version 10
- Curved arrows no longer fall apart: the arrowhead follows the last stretch of the drawn curve, and the middle circle stays within the middle half of the line, so the curve cannot hook back past its end.
- Text rotates around its centre (it rotated around the first letter). While typing a rotated label, its start stays in place.
- If Windows 11 gives the PrtScr key to the Snipping Tool ("Use the Print screen key to open screen capture", on by default), HyperShot shows a notice at start and after saving settings; clicking it opens the right Windows settings page. Registering the key can succeed in this case, so there was no warning before.
- Every screenshot starts with the red from the palette; a colour picked from the palette applies to that screenshot only (`PenColor` is no longer stored in `settings.ini`).
- Checked on Linux: compilation, arrows with the middle circle near and past the end, rotation around the centre with the start of the text kept in place.
- Not checked on Windows: the Snipping Tool notice.

## Version 10 (15.12): hide tool, curves, translation
- The cursor over the screenshot is a crosshair with a dark outline and a white core, so it can be seen on white and on black (it was the system cross, invisible on white).
- Lines and arrows have a third circle in the middle: dragging it bends the line into a smooth curve (Shift bends it symmetrically). The arrowhead follows the direction of the curve.
- **Hide** tool (**B**, button after Text): a rectangle that hides what is under it. Four effects: blur, pixelate, black bar, frosted glass. The mouse wheel switches the effect while the tool is active or on a selected area; the default is chosen in "Settings → Screenshots → Hide effect" (`RedactEffect`). The effect is applied to the real pixels, so the saved image does not contain the hidden text.
- The highlighter always draws a straight stroke (Shift: 45° steps).
- Settings: the "File name" rows are gone (the patterns stay in `settings.ini`); "Video → Quality" chooses the bitrate (auto or 2–40 Mbit/s, `VideoBitrate`).
- **Translation** of recognised text with Google Translate, DeepL or Claude and your own key ("Settings → Recognition → Translation"). No new buttons: **T** in the text view, or "Translate" in the globe menu. The translation replaces the text in place and is copied; T again brings back the original. New file `src/Translate.cs`.
- Tray: "Reload settings" is replaced by "How to use…", which opens a page with all the keys (`src/Help.cs`). `settings.ini` is re-read automatically when it changes.
- Installer: asks for the language; the choice becomes the HyperShot interface language.
- Checked on Linux: compilation, rendering (cursor shape, curved lines and arrows with the middle circle, all four hide effects, straight highlighter, settings pages in English and Russian, the help page), parsing sample Google/DeepL/Claude translation responses and laying a translation over the lines.
- Not checked on Windows: all of it live, in particular the cursor (built with Win32 calls), real requests to the three translation services, the installer language page.

## Version 9 (15.12): region sizes, rotatable text
- Region selection: **Shift** makes it square, **Ctrl** makes each side a multiple of 10, or a power of two when that is closer (254 → 256, 247 → 250, 1023 → 1024). Also works when resizing by a corner (by a side, Ctrl only); the keys can be pressed and released mid-drag. A hint is shown in the mode pill.
- The Close button is red: a red cross, with a red fill on hover.
- Text: no background while typing (the text being typed is drawn right on the screenshot, with a caret and selection); the frame can be dragged, and the circle above the text rotates it (Shift for 15° steps). Finished labels move and rotate the same way.
- The colour indicator on the toolbar has no outline and is slightly larger.
- "Show original": while Space is held, the button looks pressed and switched.
- Markup outside the region is shown semi-transparent (35 %); only the part inside goes into the screenshot.
- Checked on Linux: compilation, rendering (semi-transparent markup, rotated text, typing, red button, the original button with Space), the square and rounding maths.
- Not checked on Windows: all of it live, especially typing (input goes to a hidden field: check the Russian layout, Ctrl+V paste, arrow keys).

## Version 8 (15.12): settings window fits its content
- The settings window is no longer clipped at Windows display scales of 125–175 %: its size is computed from the widest and tallest page, the label column grows to the longest label, and OK/Cancel stick to the right edge. If the window does not fit on the screen, it is limited to the work area and the page scrolls vertically.
- Checked on Linux: all pages at 100/125/150/175 %, English and Russian, with no scroll bars.
- Not checked on Windows: the look with the real Windows fonts.

## Version 7 (15.12): fixes after version 6
- Enter confirms a shape edit just like Esc (clears the selection). With nothing selected, Enter still copies the screenshot.
- The palette and the "Colour" button are now rounded squares: the red circle was mistaken for the record button. The icon `docs/design/icons/colour.svg` was changed.
- "Show original": with the button on, holding Space shows the recognised text, and releasing it brings the original back. The hint in the mode pill says what Space will do.
- The tool and action toolbars no longer overlap at the monitor edges and in the corners: both are placed together (right/left/inside the selection, below/above/beside the vertical toolbar).
- The interface language and theme apply as soon as they are chosen in the settings: the settings are saved and the window reopens on the same page and at the same place.
- Checked on Linux: compilation, palette rendering, toolbars at the bottom-left, top-left and bottom-right corners and full screen (no overlaps).
- Not checked on Windows: all of the above live.

## Version 6 (15.12): new design, ellipse, online recognition
- Look based on the Claude Design mock-ups (`docs/design/HyperShot-design-spec.md`): dark and light themes (following the Windows theme or `Theme=system|dark|light`, chosen in "Settings → General"), 32×32 buttons, toolbars with a shadow and group separators, a mode pill at the top of the screen (Screenshot / Text / Video with the main keys), tooltips with key "chips" (shown after 0.4 s), a selection frame with a dark outline, new handles for shapes, a dashed box around the shape under the cursor, a palette with a ring around the chosen colour.
- 35 icons from the design SVGs: `tools/svg2cs.py` converts them into `src/Icons.Data.cs`, and `src/Icons.cs` draws them in code (1.8 lines, round caps). New shared files: `src/Theme.cs` (colour tokens), `src/Ui.cs` (panels, shadows, chips, tooltips, spinner), `src/ThemedMenu.cs` (themed menus).
- **Ellipse** (E key): a button after the rectangle, Shift for a circle, edited by the 4 corners of the bounding rectangle, mouse wheel for thickness, recolouring from the palette.
- Text mode: main button "Copy all / Copy selection", a language button with a code (Auto / EN / RU), line backgrounds with radius 4, a 50 % veil, in "original" every recognised word is outlined, a blue "Recognising text…" badge with a spinner.
- The recording bar has the same width in every state: a dot with a halo blinks 500/500 ms, the timer uses monospaced digits, "paused" in grey, a "Saving…" spinner, a separator before the bin, its own tooltips. On Windows 11 the window is rounded by the system.
- Tray: a monochrome icon matching the taskbar colour, with a red dot while recording, updated when the Windows theme changes. A themed menu with keys on the right in grey. New notification texts.
- Settings window: navigation on the left (General, Screenshots, Recognition, Video); fields, lists, toggles, checkboxes and radio buttons drawn in the toolbar style; the hotkey field shows keys as "chips"; a dark title bar in the dark theme.
- The image search upload page: icon, spinner, screenshot thumbnail and a "Send again" button, light or dark following the browser theme.
- New application icon (variant A from the design).
- **Online recognition**, including handwriting: "Settings → Recognition → Google Cloud Vision" and your own API key. No new buttons in the interface. The selected region is sent to Google; on an error, with no network or no key, offline recognition is used. The key is stored in `settings.ini` (`OnlineOcrKey`). New file `src/OnlineOcr.cs`.
- Checked on Linux: C# 5 compilation, rendering of all toolbars in both themes (drawing with an ellipse, palette, video, text mode and "original", the recording bar in every state, menus, all settings pages), parsing a sample Google Vision response.
- Not checked on Windows: the whole new look live (Segoe UI font, shadows, Windows 11 window rounding, dark title bar), the tray icon on a light and a dark taskbar, keys in the new settings window, a real request to Google Cloud Vision.

## Version 5 (15.12): straight pen and highlighter lines
- Pen and Highlighter with Shift held draw a straight horizontal or vertical line (by the main direction) from the point where Shift was pressed. When Shift is released, the line continues freehand from the end of the straight part. Button tooltips and the README were updated.
- Not checked on Windows: drawing with Shift itself (only the build and rendering were checked on Linux).

## Version 4 (15.12): font, dimming, English interface
- Text over the screenshot no longer looks narrow. Before, every word was squeezed to the width of its OCR box (down to 55 %). Now a line is set in Segoe UI with normal proportions: if the text does not fit, the font size of the whole line is reduced (to no less than 72 %), and a word's width is adjusted only slightly (85–110 %).
- In text mode the screenshot is dimmed and recognised lines are drawn on their own light background. Text the engines missed stays dark and stands out at once. On dark themes recognised lines also get a thin outline.
- The interface is in English by default. Russian is turned on in "Settings… → General → Interface language" or with `UiLanguage=ru` in settings.ini. Menus, tooltips and notifications switch at once, the settings window the next time it opens. All strings are written as `L.T("English", "Русский")` (new `src/L.cs`).
- Checked on Linux: C# 5 compilation, rendering of the text over the screenshot before and after (with a substitute font, as Segoe UI is not on Linux), dimming, English toolbars and settings window.
- Not checked on Windows: how Segoe UI looks on real screenshots, all translations in place in the live interface.

## Version 3 (15.12): sound and a settings window
- Sound in videos: system sound (WASAPI loopback of the default output device) and/or the microphone (the default recording device). Turned on with the "speaker" (S) and "microphone" (M) buttons on the toolbar before recording, or in the settings (`VideoSystemAudio`, `VideoMicrophone`, off by default). Both sources are converted to 48 kHz stereo, mixed and encoded as AAC 192 kbit/s by the same Media Foundation.
- Sound is tied to the recording clock: it is written 100 ms behind, gaps (loopback is silent while nothing plays) are filled with silence, and a source that runs ahead is trimmed. Pause works for sound too.
- If there is no microphone or the AAC encoder is unavailable, the video is still recorded, and the notification says which sound was not recorded.
- Settings window (tray menu → "Settings…"): hotkeys (a field where the combination is pressed), autostart, folders and file names, line thickness, recognition language and engine, video and sound options. While the window is open, the global hotkeys are off so they can be typed in.
- New files: `src/AudioCapture.cs` (WASAPI, resampler, mixer), `src/SettingsForm.cs`.
- Checked on Linux: C# 5 compilation, the 44.1→48 kHz resampler with no gaps between packets, the mixer (silence until enough is buffered, mixing, trimming), parsing 16/24-bit PCM, rendering of the sound buttons and settings pages.
- Not checked on Windows: WASAPI capture, AAC in MP4, sound sync with video on long recordings, the look of the settings window on Windows.

## Fix 1 (15.12)
- The "Finalize: 0xC00D36B3" error: the neighbouring Flush method was called instead of Finalize (vtable slot 10 instead of 11). The other slots were re-checked against mfreadwrite.h / mfobjects.h.

## What was added
- **Shift+PrtScr** (`HotkeyVideo`): select a region → "Record" button (Enter, double click) → 3 s countdown → recording. Stop: the "Stop" button, Shift+PrtScr again, a click on the tray icon, the tray menu item.
- A camera button (Ctrl+R) on the regular screenshot toolbar: record a video of the selected region.
- Recording bar: timer, pause/resume, "Stop", bin (discard). A frame around the region: blue during the countdown and pause, red while recording. Both are excluded from capture (`WDA_EXCLUDEFROMCAPTURE`, Windows 10 2004+).
- Result: MP4 (H.264, High profile, 30 fps, mouse pointer, no sound) in `Videos\HyperShot`, the file is put on the clipboard at once (CF_HDROP), and a click on the notification shows it in Explorer.
- Settings: `HotkeyVideo`, `VideoFolder`, `VideoFileNamePattern`, `VideoFps`, `VideoCursor`, `VideoCountdown`.

## How it works
- `src/ScreenRecorder.cs`: GDI BitBlt capture (StretchBlt if the region is larger than 4096×2304) into a DIB, the pointer via DrawIconEx; encoding with the Media Foundation Sink Writer (mfplat.dll and mfreadwrite.dll ship with Windows 10/11). COM objects are called directly through the vtable (slot numbers checked against mfobjects.h / mfreadwrite.h), with no SDK or NuGet. Input is RGB32 (Windows does the colour conversion itself); if the Sink Writer does not accept it, HyperShot converts frames to NV12 (BT.709) itself.
- `src/RecordingUi.cs`: the recording session, the frame and the control bar.
- Changed: `CaptureOverlay.cs` (selection mode for video, camera button), `TrayApp.cs` (hotkey, menu, saving), `Settings.cs`, README.

## Checked (Linux, mono)
- Compilation of the whole project as C# 5 (`mcs -langversion:5`, OCR replaced with a stub).
- Rendering of the video selection toolbar, the camera button and the recording bar (screenshots).
- BGRA → NV12 conversion on reference colours.

## Not checked on Windows
- The recording itself: Media Foundation calls, RGB32 input, quality and file size, CPU load (encoding is in software, not on the GPU).
- Excluding the frame and bar from capture, clicks on the bar without stealing focus, tooltips.
- Behaviour on several monitors with different scales.
