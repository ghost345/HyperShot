# HyperShot: brief for Claude Design

This document describes the whole HyperShot interface: what is on screen, why it is there, how it behaves and which states it has. The goal of the redesign is a consistent, modern look without changing behaviour or hotkeys. Pictures of the current state are in the `img/` folder next to this file.

## 1. What the program is

HyperShot is a Windows 10/11 utility in the spirit of LightShot and the Snipping Tool. It lives in the tray and has almost no window. The user presses a key, selects part of the screen and does something with it:

- a **screenshot** with markup (arrows, frames, highlighter, text) → copy / save / search for similar images;
- **offline text recognition** → the text is drawn right over the screenshot and can be selected and copied;
- a **video** of the selected region → MP4, with or without sound.

The main feeling to keep: **fast and out of the way**. From the key press to the result takes seconds; the interface appears over the screen and disappears.

## 2. Technical limits (important for the design)

- Everything is drawn by hand with GDI+ (C# WinForms, .NET Framework 4.x), with no XAML, WebView or third-party libraries. The design must be expressible with simple primitives: rounded rectangles, lines, circles, text, semi-transparent fills. Shadows, blur and animation are possible only in a simple form: a shadow is semi-transparent offset shapes, animation is redrawing on a timer. There is no real acrylic or "glass" background.
- Icons are drawn in code on a **24×24** grid with ~1.8 unit lines and round caps. New icons are easiest to hand over as a description of primitives on this grid, or as a simple SVG without gradients or filters that can be converted into lines, arcs and polygons.
- Interface font: **Segoe UI / Segoe UI Semibold**, sizes in pixels (13 px is the main size).
- Scale: all sizes are multiplied by the monitor factor `S` (1.0 = 100 %, 1.5 = 150 %). Give sizes for 100 % in the design.
- The interface is bilingual: **English** by default, switchable to **Russian**. Russian strings are on average 20–40 % longer, so the width of buttons with text must be checked in both languages.
- The overlay is one window over the whole virtual screen, all monitors at once. Toolbars must not go past the edge of the current monitor; they already have placement logic (see below).

## 3. Current visual language

| Token | Value |
|---|---|
| Accent | `#3D9BFF` (61,155,255): selection frame, active button, the main "Text" button |
| Panel background | `#1E1F24` at 94 % opacity |
| Panel border | `#3A3C44`, 1 px |
| Icons and text on a panel | `#E8EAF0` |
| Disabled icon | the same at 43 % opacity |
| Hover | white 24 % under the button |
| Active tool | accent 78 % |
| Red "record / stop" | `#EB2D2D`, `#FF5050` on hover |
| Dimming outside the selection | black 47 % |
| Radius | panel 7 px, button 5 px, hint "pills" 6 px |
| Button | 34×34 px, panel padding 4 px, gap from the selection 8 px |
| Wide buttons | "Text" 98 px, "Record" 112 px, "Copy" in text mode 128 px |

Pen colour palette (10 colours): red `#FF3B30`, orange `#FF9500`, yellow `#FFD60A`, green `#34C759`, teal `#00C7BE`, blue `#3D9BFF`, purple `#AF52DE`, pink `#FF2DA0`, white, near-black `#141414`.

## 4. Screens and elements

### 4.1. Tray

The notification area icon is the program's only permanent presence.

- **Left click** on the icon: capture a region. While recording a video: stop recording.
- **Right click**: menu. Items: Capture region · Recognise text · Record region video (each with its hotkey on the right) · Recognition language ▸ · Recognition engine ▸ · "Ctrl+PrtScr: show text over the screenshot" (check) · Ask where to save (check) · Open screenshots folder · Open videos folder · Start with Windows (check) · Settings… · Reload settings · Exit. While recording, a bold "Stop recording" item appears at the top.
- The icon tooltip while recording: "HyperShot — recording (click to stop)". The icon itself does not change at the moment. A "recording" variant, for example with a red dot, would help.
- **Notifications** (standard Windows toasts): start-up with the list of keys, "Screenshot saved", "Video saved" (explaining that the file is already on the clipboard; a click opens the folder), errors. Windows sets their look; only the wording is needed from the design.

An **application icon** is needed (`app.ico`, sizes 16–256). At the moment it is the letter "T" in a frame.

### 4.2. Selection overlay (shared by all modes)

Opens on a key press. The screen "freezes": a screenshot is shown, dimmed by 47 %.

- **Hint "pill"** at the top centre of the current monitor: "Select an area · Esc — cancel". In text and video mode it is accented (blue background) with a different text. It follows the monitor the cursor is on.
- **Selection**: inside the frame the screenshot is not dimmed; the frame is 1 px in the accent colour.
- **8 handles** at the corners and side midpoints: white 7 px squares with an accent outline. They resize; dragging inside moves the selection. Standard cursors: resize arrows, "move", crosshair.
- **Size label** "700 × 420": a pill above the top-left corner of the selection, or inside if it does not fit.
- **Pop-up hint** at the cursor for ~1 s (flash): "Thickness: 6 px", "No text found" and so on.
- Esc or right click closes the overlay.

### 4.3. Screenshot mode (PrtScr): drawing

Picture: `img/01-capture-drawing.png`.

**Vertical tool toolbar** to the right of the selection (if there is no room, to the left or inside):

| Button | Key | What it does |
|---|---|---|
| Pen | P | Freehand line. With **Shift**, a straight horizontal or vertical line from the point where Shift was pressed |
| Line | L | Straight line. Shift for 45° steps |
| Arrow | A | Arrow. Shift for 45° steps |
| Rectangle | R | Frame. Shift for a square |
| Highlighter | M | Semi-transparent wide marker (×4 thickness). Shift as for Pen. The icon shows the current colour |
| Text | T | A click places an input field, Enter fixes it, Esc cancels |
| Colour | C | A circle of the current colour. Opens a **palette** of 5×2 circles next to the toolbar, the chosen one ringed in white |
| Undo | Ctrl+Z | Undo. Set apart by a line. Disabled when there is nothing to undo |

The active tool is highlighted with the accent. Clicking it again or Esc drops the tool. The mouse wheel changes the thickness or text size (flash hint "Thickness: N px").

**Horizontal action toolbar** below the selection, right-aligned (if there is no room, above the selection or inside):

| Button | Key | What it does |
|---|---|---|
| **Text** (wide, accented) | Ctrl+T | Recognise text in the selection → text mode (4.4) |
| Search (magnifier) | Ctrl+F | Menu "Search in Google Lens / Yandex / Bing / TinEye": the screenshot goes to the browser |
| Video (camera) | Ctrl+R | Close the screenshot and record a video of the same region (4.6) |
| Copy | Ctrl+C, Enter, double click | The image with markup to the clipboard; the overlay closes |
| Save (arrow down into a tray) | Ctrl+S | Save as PNG/JPG/BMP |
| Close | Esc | Close |

**Tooltips** are dark pills: beside the vertical toolbar, below the horizontal one.

**Editing markup.** With no tool selected, a click on a shape selects it and lets you drag it at once. A selected shape gets **circle handles**: the ends of a line or arrow, the corners of a frame, the anchor points of a pen stroke. Text is selected with a dashed frame. Delete removes the shape. Changing the colour or the mouse wheel applies to the selected shape. A shape that has just been drawn shows its handles at once. States to draw: a normal shape, under the cursor ("move" cursor), selected with handles, a handle under the cursor.

### 4.4. Text mode (Ctrl+PrtScr or the "Text" button)

Picture: `img/02-text-mode.png`.

1. **Recognition** (0.5–2 s): the selection is covered with a dark veil, with an accented "Recognising text…" pill in the centre.
2. **Result.** The screenshot inside the selection is **dimmed**. Every recognised line is redrawn in place: a light rounded "background" in the colour of the original background, with the text on top in the colour of the original, in Segoe UI, sized from the letter height. This shows at once **what was recognised** (bright lines) and **what was missed** (still dimmed). On dark themes recognised lines also get a thin white outline at 35 % opacity. All the text is copied at once (flash hint "All text copied · drag to copy a part").
3. **Selecting text** with the mouse, as in an editor: accent highlight at 47 %, the selection is copied when the button is released. A double click copies a word.
4. **Space** (hold) or the eye button shows the original: the backgrounds are removed and words get thin accent rectangles, for comparison.

**Text mode toolbar** below the selection: a wide accented **Copy** (the selection or everything, Ctrl+C) · **Join lines ¶** (J, a toggle: lines are joined into paragraphs when copying) · **Language** (globe, L: language menu, recognises again at once) · **Show original** (eye, a toggle) · **Back** (left arrow, Backspace: back to drawing) · **Close**.

### 4.5. Image search

After a search engine is chosen, the browser opens a tiny local HTML page "Sending the screenshot to Google Lens…", which submits the form by itself. It can be styled like the app: logo, spinner, text. The page lives for 1–2 seconds.

### 4.6. Video recording: selection (Shift+PrtScr or the camera button)

Pictures: `img/03-video-select.png`, `img/04-video-sound-toggles.png`.

The same selection overlay, but **without drawing tools**. Toolbar below the selection:

| Button | Key | What it does |
|---|---|---|
| System sound (speaker) | S | A toggle: record what the speakers play. Off: a speaker with a cross; on: a speaker with waves on an accent background |
| Microphone | M | A toggle. Off: the microphone is crossed out |
| **Record** (wide, red, white circle + text) | Enter, double click | Start recording |
| Close | Esc | Cancel |

The toggle states are remembered between runs.

### 4.7. Video recording: while recording

Picture: `img/05-recording-bar-states.png`.

The overlay disappears and the screen is live. Two windows remain that **do not appear in the video** (Windows excludes them from capture):

- **A frame around the region**, 2 px, outside the region: blue during the countdown and pause, red while recording. Clicks go through it.
- **The recording bar**, floating, centred below the region (if it does not fit, above it or inside). It is dragged by an empty spot and does not take focus from other windows. Contents from left to right:
  - an indicator: a dot (blue: countdown, blinking red: recording, grey: paused) and text: "Recording in 3…" / "00:01:23" / "00:01:23 paused" / "Saving…";
  - **Pause / Resume** (two bars ↔ a triangle; disabled during the countdown);
  - **Stop** (red, square + "Stop"; "Cancel" during the countdown);
  - **Delete** (bin): stop and delete the file.

Recording can also be stopped with Shift+PrtScr again or a click on the tray icon. After stopping, a "Video saved" notification appears.

### 4.8. Settings window (tray → Settings…)

An ordinary fixed-size Windows dialog (~580×400) with tabs. It uses standard system controls at the moment; they can stay native, or a neat custom look in the toolbar style can be proposed.

- **General**: three hotkey fields (Capture region / Recognise text / Record video): click the field and press the combination, Backspace clears it · Interface language (English / Русский) · Start with Windows.
- **Screenshots**: Ask where to save · Folder (+ Browse…) · File name (a pattern with the date) · Line thickness (0 = auto).
- **Recognition**: Language · Engine (PaddleOCR + Windows / PaddleOCR only / Windows only) · Show recognised text over the screenshot · Enlarge small text · Join lines when copying.
- **Video**: Folder · File name · Frames per second (5–60) · Countdown, s (0–10) · Show mouse pointer · Record system sound · Record microphone.
- At the bottom: an "Open settings.ini (search engines and more)" link and OK / Cancel buttons.

## 5. Hotkeys (do not change)

PrtScr: screenshot · Ctrl+PrtScr: straight to text · Shift+PrtScr: video (again: stop). Inside the overlay: P L A R M T C, Ctrl+Z/C/S/T/F/R, Enter, Esc, Delete; in text mode: J, L, Space, Backspace, Ctrl+A; in the video selection: S, M, Enter. Hints must show the keys as they do now: "Pen (P)".

## 6. What we want from the redesign

1. One system: toolbars, pills, tooltips, the palette, the recording bar and the settings window should look like one family.
2. A new set of 24×24 icons for all buttons: Pen, Line, Arrow, Rectangle, Highlighter, Text tool, Colour, Undo, OCR "Text", Search, Video, Copy, Save, Close, Copy text, Join lines, Language, Show original, Back, System sound on/off, Microphone on/off, Record, Pause, Resume, Stop, Delete. Plus an application icon and, if possible, a "recording" variant of the tray icon.
3. States for every button: normal, hover, active (toggle on or tool selected), disabled, pressed.
4. Legibility over any background: light, dark, busy. The toolbars lie right on the screenshot.
5. Text mode: the backgrounds and dimming must clearly separate "recognised" from "missed", but the text itself must read as ordinary text, without feeling like "stickers".
6. Compactness: the toolbars should not cover the selected region more than they do now.

The result is easiest to use as mock-ups of the main screens (4.3, 4.4, 4.6, 4.7, 4.8) on light and dark backgrounds, in English and Russian, with a token table (colours, radii, sizes, fonts) and 24×24 SVG icons.
