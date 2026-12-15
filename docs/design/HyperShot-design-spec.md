# HyperShot: design spec for implementation

This is the answer to `HyperShot-design-brief.md`. Behaviour and hotkeys from the brief do not change, except for the items in section 1. All sizes are given for 100 % scale. Multiply them by the monitor factor `S` and round. Lines are never thinner than 1 physical pixel.

## 0. What is in the `design/` folder

| Path | What it is |
|---|---|
| `HyperShot-design-spec.md` | this document |
| `screens/*.png` | mock-ups of all screens (captures of the canvas). They use the Inter font, the program uses Segoe UI, so text widths may differ slightly |
| `icons/*.svg` | 35 icons, 24×24 grid, `stroke-width 1.8`, `currentColor` |
| `app-icon/app-uv.ico` | application icon, recommended variant A (16, 20, 24, 32, 40, 48, 64, 96, 128, 256) |
| `app-icon/app-graphite.ico` | fallback variant B |
| `app-icon/app-uv-256.png` | variant A as a 256 px PNG |
| `tray/*.ico`, `tray/*.svg` | tray icon: for a dark and a light taskbar, normal and "recording" |

Only `icons/` is kept in the repository; the other files were part of the design hand-off.

Mock-ups mapped to the sections of the brief:

| File | Brief section | Theme · language |
|---|---|---|
| `01-Main.png` | 4.3 drawing, palette open | dark · EN |
| `02-CaptureLight.png` | 4.3 editing a shape, typing text, flash | light · RU |
| `03-TextDark.png` | 4.4 recognition result, text selection | dark · EN |
| `04-TextLight.png` | 4.4 "original" (Space) | light · RU |
| `05-Video.png` | 4.6 choosing the video region | dark · EN |
| `06-Recording.png` | 4.7 recording, frame, tray icon | light · RU |
| `07-RecStates.png` | 4.7 all recording bar states | both |
| `08-Settings.png` | 4.8 settings window | dark EN / light RU |
| `09-Tray.png` | 4.1 tray menu, icon, notification texts | both |
| `10-Search.png` | 4.5 search upload page | light EN / dark RU |
| `11-Components.png` | all components and their states | both |
| `12-Icons.png` | icons and the application icon | — |
| `13-Tokens.png` | token tables (same as section 3) | — |

## 1. What changed compared with the brief

1. **Two interface themes: dark and light.** By default the theme follows the Windows app theme (`HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`). Add `Theme=system|dark|light` to `settings.ini`. If convenient, a **Theme** row can be added under Interface language in Settings → General: a System / Dark / Light dropdown (not on the mock-up).
2. **New "Ellipse" tool**, key **E**. It sits in the toolbar right after Rectangle. With Shift it draws a circle. Its handles are the 4 corners of the bounding rectangle, as for the frame. The mouse wheel changes the thickness, as for the other shapes.
3. **32×32 buttons instead of 34×34**; the icon is drawn at 20 px (24 grid × 0.833, line ≈ 1.5 px). Panel radius 10, button radius 6.
4. **Group separators in the action toolbar:** `Text | Search, Video | Copy, Save | Close`. In the vertical toolbar: `tools | Colour | Undo`.
5. **The mode pill at the top** now names the mode (Screenshot / Text / Video) and shows the main keys (see 5.1). For screenshots the pill is dark or light by theme, for text it is blue (accent-fill), for video it follows the theme with a red dot.
6. **Text mode toolbar:**
   - the main button changes its label: **Copy all** (nothing selected) / **Copy selection** (something selected);
   - the language button shows the current language as text: globe + `Auto` / `EN` / `RU` + down arrow;
   - Join lines and Show original are toggles, with a blue fill when on.
7. **The recording bar has one width in every state:** indicator slot 148 px, Stop/Cancel button 96 px. A separator stands before the Delete button.
8. **Hover and press darken the blue and red buttons** instead of lightening them. This keeps the white text contrasting (≥ 4.5:1).
9. **Tray icon:** a monochrome glyph (selection corners + T). Its colour depends on the taskbar theme (`SystemUsesLightTheme`). While recording, a red dot with a transparent cut-out around it appears. Files in `tray/`.
10. **Settings window:** pages on the left (160 px side navigation) instead of system tabs at the top. All controls are drawn in code in the toolbar style (see 5.8).
11. **Selection frame:** 1 px accent plus 1 px black 30 % outside, so the frame is visible on light blue and white.
12. **Text mode:** a line background now has radius 4 and padding 2 × 6. The 28 % white outline only on lines with a dark background. Missed lines stay under the 50 % veil.

## 2. Themes

Panels (tools, actions, recording bar, palette, tooltips, flash, size label, tray menu, settings window) are drawn in the chosen theme. These do not depend on the theme:
- the selection frame, handles, dimming, the text mode veil;
- blue (accent-fill) and red (record) buttons;
- the blue text mode pill.

## 3. Tokens

### 3.1 Colour

| Token | Dark | Light | Where |
|---|---|---|---|
| accent | `#3D9BFF` | `#3D9BFF` | selection frame, handle outline, word outline in "original", focus |
| accent-fill | `#1F6FD9` | `#1F6FD9` | active tool/toggle, main button, text mode pill |
| accent-fill hover / pressed | `#1C66C9` / `#17549F` | same | |
| record | `#D92D27` | `#D92D27` | Record, Stop, frame while recording |
| record hover / pressed | `#C4241E` / `#A81E19` | same | |
| rec-dot | `#FF453A` | `#D92D27` | blinking dot, dot on the tray icon (always `#FF453A` in the tray) |
| paused-dot | `#8A8F99` | `#8A8F99` | pause |
| panel | `#1C1D21`, 94 % | `#FFFFFF`, 96 % | background of panels, pills, tooltips, flash; menus and the settings window are opaque |
| panel-border | `#383A42` | `#D3D6DD` | 1 px along the inner edge of a panel |
| icon / text | `#E9EBF0` | `#24262C` (text `#1E2025`) | |
| text-secondary | `#A9ADB8` | `#5A5F6A` | hints, keys in menus, "paused" |
| hover | white 10 % | black 6 % | under a button |
| pressed | white 17 % | black 11 % | |
| disabled | icon 35 % | icon 35 % | for blue/red buttons the whole button at 40 % |
| separator | `#3A3C44` | `#DADDE3` | |
| tooltip fill / border | `#2A2B31` / `#40424A` | `#FFFFFF` / `#D3D6DD` | |
| key-chip fill / text | white 12 % / `#D5D8DF` | black 7 % / `#3B3F48` | |
| selected-tint / text | `#3D9BFF` 18 % / `#8CC2FF` | `#1F6FD9` 12 % / `#1A5CB8` | active settings navigation item, links |
| field / field-border | `#141518` / `#40424A` | `#FFFFFF` / `#C9CDD5` | settings fields |
| window nav background | `#17181B` | `#F4F5F7` | left column of the settings |
| dim | black 50 % | same | screen outside the selection |
| text veil | black 50 % | same | inside the selection in text mode |
| frame hairline | black 30 % | same | 1 px outside the selection frame |
| text selection | accent-fill 50 % | same | |
| chip outline | white 28 % | same | only lines with a dark background |

The pen palette does not change (the 10 colours from the brief).

### 3.2 Sizes

| Element | Value |
|---|---|
| Icon button | 32 × 32, 20 × 20 icon centred |
| Panel padding · gap between buttons | 4 · 2 |
| Separator in a horizontal toolbar | 1 × 20, 3 margin left and right |
| Separator in a vertical toolbar | 20 × 1, 3 margin top and bottom |
| Wide button (Text, Copy all, Record, Stop) | height 32, padding left 9 / right 12, icon 20, gap 6, text 13 Semibold |
| Gap between a toolbar and the selection | 8 |
| Size label | height 22, padding 8, 6 above the selection (inside, 6 from the edge, if it does not fit) |
| Tooltip | height 28, padding 10, gap 6 between items, 6 from the panel |
| Mode pill | height 32, padding 10 / 12, 16 from the top of the current monitor, centred |
| Flash | height 28, padding 12, at the cursor: 16 to the right and 20 below |
| Palette | circles 22, gap 8, padding 10; selected: a 2 px ring in the panel background colour, then 2 px `ring` (white in dark, `#24262C` in light) |
| Selection handles | 8 × 8 square |
| Shape handles | circle Ø 9, Ø 13 under the cursor |
| Recording bar | indicator slot 148, Stop/Cancel 96; the bar is 10 below the recording frame |
| Recording frame | 2 px, outside the region |
| Tray menu | item 30, width 340, submenu 220, padding 4 |
| Settings window | 600 × 440, title 32, navigation 160, footer 52, field height 30, label 140, control 240 |

### 3.3 Radii

panel 10 · button 6 · mode pill, menu, window 8 · tooltip, size label, flash 6 (8 is also fine for flash) · key "chip", text line background, checkbox 4 · selection handles 0.

### 3.4 Font (Segoe UI)

| Role | Size and weight | Where |
|---|---|---|
| body | 13 Regular | menus, settings, hints in the pill |
| label | 13 Semibold | button labels, mode title in the pill, timer |
| small | 12 Regular | tooltips, flash |
| size | 12 Semibold | size label |
| key | 11 Semibold | key "chips" |
| section | 11 Semibold, UPPER CASE, `text-secondary` | settings section headers |

The `00:01:23` timer is drawn with monospaced digits: each digit in a cell as wide as the widest digit, otherwise the timer jitters.

### 3.5 Panel shadow (GDI+)

Before the panel fill, semi-transparent rounded rectangles are drawn with no X offset:
- **dark:** the panel shape offset y+1, black α 22 %; then 3 shapes grown by 1, 2 and 3 px, offset y+4, α 12 / 8 / 4 %;
- **light:** y+1, α 6 %; then 3 shapes +1 / +2 / +3 px, offset y+4, α 9 / 6 / 3 %.

Tooltips and pills get the same shadow. Handles have no shadow.

## 4. Common elements

**Panel.** A rounded `panel` rectangle, 1 px `panel-border` along the inner edge, shadow (3.5).

**Icon button states.**

| State | Background | Icon |
|---|---|---|
| normal | none | `icon` |
| hover | `hover` | `icon` |
| pressed | `pressed` | `icon` |
| active (tool selected / toggle on) | `accent-fill` | white |
| active + hover | `accent-fill hover` | white |
| disabled | none | `icon` 35 % |

**Blue and red buttons:** normal `accent-fill`/`record`, hover and pressed use the dark shades from 3.1, disabled makes the whole button 40 %. Text and icon are white.

**Tooltip:** `Name` + key chip + an optional note in `text-secondary`. For example: `Pen [P] Shift — straight line`. For the vertical toolbar the tooltip is beside it (on the side away from the selection), vertically centred on the button. For a horizontal toolbar it is below, left-aligned with the button. If it does not fit on the monitor, show it on the other side. It appears after 400 ms, with no animation.

**Key chip:** 11 Semibold, padding 3 × 5, radius 4, `key-chip`. Combinations are one chip: `Ctrl+T`. In the settings they are separate chips with `+` between them.

**Selection frame:** 1 px `accent` along the outline, 1 px black 30 % outside. Everything outside is dimmed (`dim`). Handles: 8 squares 8 × 8, white, 1 px `#1F6FD9` outline, centred on the frame. Handles are visible in video mode and while selecting. They can be shown in drawing mode too, but mock-up 01 leaves them out so they are not confused with shape handles; your choice.

**Shapes: editing states.**
- normal: no decoration;
- under the cursor: a 1 px dashed `accent` line (3 on / 3 off) around the bounding rectangle +4 px, SizeAll cursor;
- selected: handles, a white circle Ø 9 with a 1.5 px `accent-fill` outline;
- handle under the cursor: a circle Ø 13, `accent-fill` fill, 2 px white outline;
- text: selected and being edited, a 1 px dashed `accent` frame, padding 2 × 6, a 2 px caret in the text colour.

**Palette:** opens next to the Colour button, on the side of the selection, centred on the button. The colour `#FFFFFF` gets an inner outline of black 25 %, `#141414` of white 25 %.

**Colour button:** a 1.4 px ring in the icon colour (60 %) with a Ø 12.4 circle of the current colour inside. The bar under the Highlighter icon is the current colour. (Since version 7 the swatches and the Colour button are rounded squares, and since version 9 the Colour button has no outline.)

## 5. Screens

### 5.1 Mode pill (all modes)

`[18 icon] Title │ hint [Chip] word [Chip] word`. Separator 1 × 16 in the text colour at 30 %. Hint in 13 Regular: `text-secondary` on the dark and light pills, white 85 % on the blue one.

| State | EN | RU |
|---|---|---|
| Screenshot, before selecting | **Screenshot** │ Drag to select · `Esc` cancel | **Снимок** │ Выделите область · `Esc` отмена |
| Screenshot, with a selection | **Screenshot** │ `Enter` copy · `Esc` cancel | **Снимок** │ `Enter` копировать · `Esc` отмена |
| Text, before selecting | **Text** │ Drag over text · `Esc` cancel | **Текст** │ Выделите текст · `Esc` отмена |
| Text, result | **Text** │ 9 lines recognised · `Space` original · `Esc` close | **Текст** │ Распознано строк: 9 · `Пробел` оригинал · `Esc` закрыть |
| Text, original (Space held) | **Original** │ Release `Space` — back to text | **Оригинал** │ Отпустите `Пробел` — вернуться к тексту |
| Video | **Video** │ Drag to select · `Enter` record · `Esc` cancel | **Видео** │ Выделите область · `Enter` запись · `Esc` отмена |

Icons: screenshot `capture.svg`, text `ocr.svg` (`accent-fill` pill), video a red Ø 10 dot (`rec-dot`).

### 5.2 Drawing (PrtScr) · mock-ups 01, 02

**Vertical toolbar:** Pen, Line, Arrow, Rectangle, **Ellipse**, Highlighter, Text │ Colour │ Undo. Placed to the right of the selection, top-aligned with it (then the placement logic from the brief).

**Action toolbar** below the selection, right-aligned: **[Text]** │ Search, Video │ Copy, Save │ Close.

Tooltips:

| Button | EN | RU |
|---|---|---|
| Pen | Pen `P` Shift — straight line | Перо `P` Shift — прямая |
| Line | Line `L` Shift — 45° steps | Линия `L` Shift — шаг 45° |
| Arrow | Arrow `A` Shift — 45° steps | Стрелка `A` Shift — шаг 45° |
| Rectangle | Rectangle `R` Shift — square | Рамка `R` Shift — квадрат |
| Ellipse | Ellipse `E` Shift — circle | Эллипс `E` Shift — круг |
| Highlighter | Highlighter `M` Shift — straight line | Маркер `M` Shift — прямая |
| Text | Text `T` Click, type, Enter | Текст `T` Клик, ввод, Enter |
| Colour | Colour `C` Wheel — thickness | Цвет `C` Колесо — толщина |
| Undo | Undo `Ctrl+Z` | Отменить `Ctrl+Z` |
| Text (OCR) | Recognise text `Ctrl+T` | Распознать текст `Ctrl+T` |
| Search | Search similar images `Ctrl+F` | Найти похожие картинки `Ctrl+F` |
| Video | Record video of this area `Ctrl+R` | Записать видео этой области `Ctrl+R` |
| Copy | Copy `Ctrl+C` or Enter | Копировать `Ctrl+C` или Enter |
| Save | Save `Ctrl+S` | Сохранить `Ctrl+S` |
| Close | Close `Esc` | Закрыть `Esc` |

Main button label: `Text` / `Текст`.

Flash: `Thickness: 6 px` / `Толщина: 6 px` · `Text size: 18 px` / `Размер текста: 18 px` · `Copied` / `Скопировано` · `Saved` / `Сохранено`.

### 5.3 Text mode · mock-ups 03, 04

1. **Recognition:** a 50 % veil inside the selection, with a blue pill in the centre (`accent-fill`, height 32, radius 8): a 16 spinning spinner + `Recognising text…` / `Распознаю текст…`, 13 Semibold, white.
2. **Result:** a 50 % veil over the whole selection. For every recognised line, on top of the veil:
   - rectangle = the OCR line box grown by 6 px horizontally and 2 px vertically, radius 4;
   - fill = the background colour of the original (median of the pixels along the edge of the line box), text = the text colour of the original, Segoe UI, sized from the letter height;
   - if the background brightness is < 0.35, a 1 px white 28 % outline.
   Missed lines stay under the veil.
3. **Text selection:** `accent-fill` 50 % under the glyphs (after the background fill, before the text). I-beam cursor over the lines.
4. **Original (Space or the eye button):** no veil inside the selection and no backgrounds; every recognised word is outlined with 1 px `accent`, the word rectangle +1 px, radius 2. Missed words have no outline, which shows what was missed.

**Toolbar:** **[Copy all / Copy selection]** │ Join lines (toggle), Language (globe + code + arrow), Show original (toggle) │ Back, Close.

| Button | EN | RU |
|---|---|---|
| Main, no selection | Copy all · tooltip `Ctrl+C` | Копировать всё |
| Main, with a selection | Copy selection · `Ctrl+C` | Копировать выделенное |
| Join lines | Join lines when copying `J` on/off | Склеивать строки при копировании `J` вкл/выкл |
| Language | Recognition language `L` | Язык распознавания `L` |
| Show original | Show original `Space` or hold | Показать оригинал `Пробел` или удерживайте |
| Back | Back to drawing `Backspace` | Назад к рисованию `Backspace` |
| Close | Close `Esc` | Закрыть `Esc` |

Language button: height 32, padding 7 / 10, globe 20, text 12 Semibold (`Auto`/`Авто`, `EN`, `RU`, `EN+RU`), arrow 14. The language menu is styled like the tray menu (5.9).

Flash: `All text copied · drag to copy a part` / `Весь текст скопирован · выделите, чтобы скопировать часть` · `Selection copied` / `Выделенное скопировано` · `No text found` / `Текст не найден`.

### 5.4 Image search · mock-up 10

A local HTML page, theme from `prefers-color-scheme`. Centred: the 56 application icon (PNG from `app-icon/`), a 20 `accent` spinner + an 18 Semibold heading `Sending the screenshot to Google Lens…` / `Отправляем снимок в Google Lens…` (the search engine name is filled in), a 13 line `The results open in this tab in a moment.` / `Результаты откроются в этой вкладке через секунду.`, a screenshot thumbnail up to 240 wide (radius 8, 1 px border), an outline button `Nothing happening? Send again` / `Ничего не происходит? Отправить ещё раз` (submits the form again). Background: light `#F4F5F7`, dark `#16171A`.

### 5.5 Choosing the video region · mock-up 05

The overlay is as for a screenshot, with 8 handles and a size label. Toolbar below the selection, right-aligned: System sound, Microphone │ **[● Record]** │ Close.

| Button | EN | RU |
|---|---|---|
| System sound off / on | System sound: off `S` / on `S` | Звук системы: выкл `S` / вкл `S` |
| Microphone off / on | Microphone: off `M` / on `M` | Микрофон: выкл `M` / вкл `M` |
| Record | Start recording `Enter` | Начать запись `Enter` |
| Close | Cancel `Esc` | Отмена `Esc` |

Icons: off is `sound_off` / `mic_off` in the normal state; on is `sound_on` / `mic_on` in the active state (blue fill). Record label: `Record` / `Запись`.

### 5.6 While recording · mock-ups 06, 07

**Frame**, 2 px outside the region: `accent` during the countdown and pause, `record` while recording.

**Recording bar**, in the app theme, centred below the region, 10 px from the frame. From left to right:
1. **Indicator**, 148 px slot, 10 left padding: a Ø 8 dot + 13 Semibold text.
   - countdown: `accent` dot, `Recording in 3…` / `Запись через 3…`;
   - recording: `rec-dot` dot with a 3 px halo (same colour, 25 %), blinks 500 ms on / 500 ms off, text `00:01:23`;
   - paused: `paused-dot` dot, `00:01:23` + ` paused` / ` пауза` (Regular, `text-secondary`);
   - saving: a 14 `text-secondary` spinner, `Saving…` / `Сохранение…`.
2. **Pause / Resume**: `pause.svg` ↔ `resume.svg`; disabled during the countdown and while saving. Tooltip: `Pause` / `Пауза`, `Resume` / `Продолжить`.
3. **Stop**: red, width 96, `stop.svg` + `Stop` / `Стоп`; `Cancel` / `Отмена` during the countdown; disabled while saving. Tooltip: `Stop Shift+PrtScr` / `Стоп Shift+PrtScr`.
4. Separator.
5. **Delete**: `delete.svg`. Tooltip: `Stop and delete the file` / `Остановить и удалить файл`. Disabled while saving.

Recording bar tooltips are shown above it if there is little room below.

### 5.7 Tray · mock-up 09

**Icon:** `tray/tray-for-dark-taskbar*.ico` (white glyph) if `SystemUsesLightTheme = 0`; otherwise `tray/tray-for-light-taskbar*.ico`. While recording, the `-recording` variants. If the Windows theme changes (`WM_SETTINGCHANGE` with `ImmersiveColorSet`), update the icon.

Icon tooltip: `HyperShot` when idle; `HyperShot — recording (click to stop)` / `HyperShot — идёт запись (нажмите, чтобы остановить)`.

**Menu** in the app theme (opaque), radius 8, padding 4, item 30 (radius 6, hover `hover`). Columns: check 20 │ text │ key (12, `text-secondary`) │ submenu arrow 16. Separator 1 px with 8 margins at the sides and 4 above and below. A submenu opens away from the screen edge.

Items EN / RU (while recording, a bold item with a red dot comes first):

```
● Stop recording                          ● Остановить запись
─                                         ─
Capture region            PrtScr          Снимок области            PrtScr
Recognise text            Ctrl+PrtScr     Распознать текст          Ctrl+PrtScr
Record region video       Shift+PrtScr    Видео области             Shift+PrtScr
─                                         ─
Recognition language  ›                   Язык распознавания  ›
Recognition engine    ›                   Движок распознавания  ›
✓ Ctrl+PrtScr: show text over the screenshot   ✓ Ctrl+PrtScr: текст поверх снимка
  Ask where to save                         Спрашивать, куда сохранять
─                                         ─
Open screenshots folder                   Открыть папку снимков
Open videos folder                        Открыть папку видео
─                                         ─
✓ Start with Windows                      ✓ Запускать с Windows
Settings…                                 Настройки…
Reload settings                           Перечитать настройки
─                                         ─
Exit                                      Выход
```

**Notifications** (drawn by Windows, only the text is ours):

| Event | EN: title / text | RU: title / text |
|---|---|---|
| Start-up | HyperShot is running / PrtScr — screenshot · Ctrl+PrtScr — text · Shift+PrtScr — video | HyperShot запущен / PrtScr — снимок · Ctrl+PrtScr — текст · Shift+PrtScr — видео |
| Screenshot saved | Screenshot saved / Also on the clipboard. Click to open the folder. | Снимок сохранён / Он уже в буфере обмена. Нажмите, чтобы открыть папку. |
| Video saved | Video saved · 00:01:23 / The file is on the clipboard — paste it into a chat. Click to open the folder. | Видео сохранено · 00:01:23 / Файл в буфере обмена — вставьте его в чат. Нажмите, чтобы открыть папку. |
| Key in use | PrtScr is used by another app / Choose another key in Settings → General. | PrtScr занята другой программой / Выберите другую клавишу: Настройки → Основные. |
| Error | Couldn’t save the video / {reason}. Nothing was deleted. | Не удалось сохранить видео / {причина}. Ничего не удалено. |

### 5.8 Settings window · mock-up 08

An ordinary Windows window with the standard frame: the system title bar can stay. The content is drawn in code.

- **Navigation on the left**, 160 px, `window nav background`, 1 px `panel-border` on the right. Items: height 32, radius 6, 18 icon + 13 text, gap 10. Active item: `selected-tint` background and text, Semibold.
  Pages: General · Screenshots · Recognition · Video / Основные · Снимки · Распознавание · Видео. Icons: `capture`, `save`, `ocr`, `video`.
- **Content on the right:** padding 16 / 24, rows 10 apart. Section header 11 Semibold, upper case, `text-secondary`. A row: label 140 + 12 + control 240.
- **Controls:**
  - field: height 30, radius 6, 1 px `field-border`, `field` background;
  - focused field: 1 px `accent-fill` + a 1 px `accent-fill` ring;
  - hotkey field: key chips joined by `+`; when focused, grey text `Press a key combination…` / `Нажмите сочетание клавиш…`, with `Backspace clears the field.` / `Backspace очищает поле.` below the field;
  - dropdown: a field + a 16 `chevron.svg` on the right;
  - toggle: 36 × 20, on: `accent-fill` track, white Ø 16 knob;
  - checkbox: 16, radius 4, on: `accent-fill` fill and a white `check.svg`;
  - radio: Ø 16, on: a 5 px `accent-fill` ring with a white centre;
  - `Browse…` / «Обзор…» button: outlined, like Cancel;
  - number fields (thickness, FPS, countdown): an 80 wide field.
- **Footer** 52, 1 px `panel-border` on top: on the left a 12 `selected-tint text` link `Open settings.ini (search engines and more)` / `Открыть settings.ini (поисковики и др.)`; on the right `OK` (blue, min width 84) and `Cancel` / `Отмена` (1 px `field-border` outline, min width 84).

The Screenshots and Video pages are not drawn on the mock-up. Build them from the same rows and controls, with the fields in the order from brief 4.8. On the Recognition page the engines get the notes `more accurate` / `faster` (`точнее` / `быстрее`) in `text-secondary`.

(Since version 8 the window is sized from its content instead of a fixed 600 × 440.)

## 6. Icons

- Files `icons/*.svg`: 24 × 24 grid, `stroke-width 1.8`, round caps and joins, 2 px margin, only `path` / `rect` / `circle` / `ellipse` with no gradients. Path commands: `M L H V A` and their relative forms. `a` arcs are converted to `GraphicsPath.AddArc` (or to Béziers).
- In buttons, draw at 20 px: matrix ×0.8333, pen width 1.8 × 0.8333 × S. `LineCap/LineJoin = Round`. `SmoothingMode.AntiAlias`, `PixelOffsetMode.Half`.
- Fills: `record`, `stop`, `pause`, `resume` are solid `currentColor`. The bar at the bottom of `highlighter` and the swatch in `colour` are the current pen colour (the SVG uses `#FF3B30` as an example).
- `spinner.svg`: a 25 % ring + a 90° arc. Rotate on a timer: 1 turn per 800 ms, ~30 fps.

| File | Button |
|---|---|
| `pen` `line` `arrow` `rect` `ellipse` `highlighter` `texttool` `colour` `undo` | tools |
| `ocr` `search` `video` `copy` `save` `close` | action toolbar; `ocr` is also the text mode pill and the tray icon glyph |
| `copytext` `join` `language` `original` `back` | text mode |
| `sound_on` `sound_off` `mic_on` `mic_off` `record` | video selection |
| `pause` `resume` `stop` `delete` | recording bar |
| `capture` | screenshot pill, General page |
| `spinner` `chevron` `chevron_r` `check` `folder` | utility |

## 7. Application icon

`app-icon/app-uv.ico` is variant A: a UV gradient like Hyper Texture Viewer's (black at the bottom left, red at the right, green at the top, "screen" blending), white selection corners and a T, a 1 px glyph shadow. It is the same old "T in a frame", only neater. Variant B `app-graphite.ico` is a graphite square with a blue T, if something calmer is needed.

## 8. Animation

Timer-driven only, with no smooth transitions:
- the recording dot blinks 500 / 500 ms;
- spinners turn, 800 ms per turn;
- a tooltip appears after 400 ms, flash stays for 1 s;
- nothing else is animated: button states change instantly.
