using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace HyperShot
{
    /// <summary>
    /// "How to use" page from the tray menu: a small local HTML page in the interface language, light or dark
    /// by the browser theme. Written to %TEMP% and opened in the default browser; works offline.
    /// </summary>
    internal static class Help
    {
        public static void Show(Settings s)
        {
            string path = Path.Combine(Path.GetTempPath(), "HyperShot-help-" + L.Code + ".html");
            File.WriteAllText(path, Build(s), new UTF8Encoding(false));
            ProcessStartInfo psi = new ProcessStartInfo(path);
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        private static string K(string key) { return "<kbd>" + Esc(key) + "</kbd>"; }

        private static string Esc(string t)
        {
            return t.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        private static void Table(StringBuilder sb, string title, string[,] rows)
        {
            sb.Append("<h2>").Append(Esc(title)).Append("</h2><table>");
            for (int i = 0; i < rows.GetLength(0); i++)
                sb.Append("<tr><td>").Append(rows[i, 0]).Append("</td><td>").Append(Esc(rows[i, 1])).Append("</td></tr>");
            sb.Append("</table>");
        }

        internal static string Build(Settings s)
        {
            string cap = TrayApp.KeyName(s.HotkeyCapture), txt = TrayApp.KeyName(s.HotkeyText), vid = TrayApp.KeyName(s.HotkeyVideo);
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"").Append(L.Code).Append("\"><head><meta charset=\"utf-8\"><title>")
              .Append(Esc(L.T("How to use HyperShot", "Как пользоваться HyperShot"))).Append("</title><style>")
              .Append(":root{color-scheme:light dark;--bg:#F4F5F7;--fg:#1E2025;--sub:#5A5F6A;--card:#fff;--line:#DADDE3;--chip:rgba(0,0,0,.07);--acc:#1F6FD9}")
              .Append("@media (prefers-color-scheme:dark){:root{--bg:#16171A;--fg:#E9EBF0;--sub:#A9ADB8;--card:#1C1D21;--line:#383A42;--chip:rgba(255,255,255,.12);--acc:#3D9BFF}}")
              .Append("body{margin:0;background:var(--bg);color:var(--fg);font:15px/1.5 'Segoe UI',system-ui,sans-serif}")
              .Append("main{max-width:860px;margin:0 auto;padding:32px 24px 48px}h1{font-size:26px;margin:0 0 4px}")
              .Append("h2{font-size:17px;margin:28px 0 8px}p.sub{color:var(--sub);margin:0 0 8px}")
              .Append("table{width:100%;border-collapse:collapse;background:var(--card);border:1px solid var(--line);border-radius:8px;overflow:hidden}")
              .Append("td{padding:7px 12px;border-top:1px solid var(--line);vertical-align:top}tr:first-child td{border-top:0}td:first-child{width:38%;white-space:nowrap}")
              .Append("kbd{font:600 12px 'Segoe UI',sans-serif;background:var(--chip);border-radius:4px;padding:2px 6px;margin-right:2px}")
              .Append("a{color:var(--acc)}</style></head><body><main>");
            sb.Append("<h1>HyperShot</h1><p class=\"sub\">")
              .Append(Esc(L.T("Screenshots with markup, text recognition and screen video. HyperShot lives in the tray, next to the clock.",
                  "Снимки экрана с разметкой, распознавание текста и видео с экрана. HyperShot живёт в трее, рядом с часами.")))
              .Append("</p>");

            Table(sb, L.T("Start", "Начать"), new string[,] {
                { K(cap), L.T("Capture a region: select it with the mouse, then draw, copy or save", "Снимок области: выделите мышью, потом рисуйте, копируйте или сохраняйте") },
                { K(txt), L.T("Recognise text in a region: it is copied and shown over the screenshot", "Распознать текст в области: он копируется и показывается поверх снимка") },
                { vid.Length > 0 ? K(vid) : "—", L.T("Record a video of a region; press again to stop", "Записать видео области; нажмите ещё раз, чтобы остановить") },
                { L.T("Click the tray icon", "Клик по значку в трее"), L.T("Capture a region (or stop recording)", "Снимок области (или остановить запись)") } });

            Table(sb, L.T("While selecting", "При выделении"), new string[,] {
                { K("Shift"), L.T("Square region", "Квадратная область") },
                { K("Ctrl"), L.T("Round the sides to multiples of 10 or powers of two (256, 512…)", "Стороны кратны 10 или степени двойки (256, 512…)") },
                { L.T("Handles and frame", "Маркеры и рамка"), L.T("Resize and move the region", "Менять размер и двигать область") },
                { K("Esc") + " " + L.T("or right click", "или правый клик"), L.T("Cancel", "Отмена") } });

            Table(sb, L.T("Drawing", "Рисование"), new string[,] {
                { K("P"), L.T("Pen; Shift — straight horizontal or vertical line", "Перо; Shift — ровная горизонталь или вертикаль") },
                { K("L") + K("A"), L.T("Line, arrow; Shift — 45° steps; the middle circle bends them", "Линия, стрелка; Shift — шаг 45°; средний кружок их изгибает") },
                { K("R") + K("E"), L.T("Rectangle, ellipse; Shift — square, circle", "Прямоугольник, эллипс; Shift — квадрат, круг") },
                { K("M"), L.T("Highlighter (straight); Shift — horizontal or vertical", "Маркер (прямой); Shift — по горизонтали или вертикали") },
                { K("T"), L.T("Text: click, type, Enter; drag the frame to move, the circle above to rotate", "Текст: клик, ввод, Enter; рамку тащить, кружок сверху — поворот") },
                { K("B"), L.T("Hide: blur, pixelate, black bar or frosted glass; the mouse wheel switches the effect", "Скрыть: размытие, пикселизация, чёрная плашка или матовое стекло; колесо мыши меняет эффект") },
                { K("C"), L.T("Colour", "Цвет") },
                { L.T("Mouse wheel", "Колесо мыши"), L.T("Line thickness or text size", "Толщина линии или размер текста") },
                { L.T("Click a shape", "Клик по фигуре"), L.T("Select it: drag it, pull its circles, Delete removes it", "Выделить: тащить, тянуть за кружки, Delete удаляет") },
                { K("Ctrl+Z"), L.T("Undo", "Отменить") } });

            Table(sb, L.T("Result", "Результат"), new string[,] {
                { K("Ctrl+C") + " " + K("Enter") + " " + L.T("or double click", "или двойной клик"), L.T("Copy the picture", "Копировать картинку") },
                { K("Ctrl+S"), L.T("Save to a file", "Сохранить в файл") },
                { K("Ctrl+T"), L.T("Recognise the text", "Распознать текст") },
                { K("Ctrl+F"), L.T("Search by image (Google Lens, Yandex, Bing, TinEye)", "Поиск по картинке (Google Lens, Яндекс, Bing, TinEye)") },
                { K("Ctrl+R"), L.T("Record a video of this region", "Записать видео этой области") } });

            Table(sb, L.T("Recognised text", "Распознанный текст"), new string[,] {
                { L.T("Drag", "Протянуть"), L.T("Select and copy a part; double click copies a word", "Выделить и скопировать часть; двойной клик — слово") },
                { K(L.T("Space", "Пробел")), L.T("Hold to compare with the original", "Удерживать — сравнить с оригиналом") },
                { K("J"), L.T("Join lines into paragraphs when copying", "Склеивать строки в абзацы при копировании") },
                { K("L"), L.T("Recognition language", "Язык распознавания") },
                { K("T"), L.T("Translate the text (online, set up in Settings → Recognition)", "Перевести текст (онлайн, настраивается в «Настройки → Распознавание»)") },
                { K("Backspace"), L.T("Back to drawing", "Назад к рисованию") } });

            Table(sb, L.T("Video", "Видео"), new string[,] {
                { K("S") + K("M"), L.T("System sound and microphone on or off before recording", "Включить или выключить звук системы и микрофон перед записью") },
                { K("Enter"), L.T("Start recording (after a countdown)", "Начать запись (после отсчёта)") },
                { L.T("Recording bar", "Панель записи"), L.T("Pause, Stop, or the bin to discard; the video goes to the clipboard and the Videos folder", "Пауза, «Стоп» или корзина, чтобы удалить; видео попадает в буфер обмена и в папку «Видео»") } });

            sb.Append("<h2>").Append(Esc(L.T("Recognition languages", "Языки распознавания"))).Append("</h2><p>")
              .Append(Esc(L.T("Text is recognised offline in every language whose Windows OCR component is installed: usually the languages of Windows itself. To add one: Windows Settings → Time & language → Language & region → the language → “…” → Language options → “Optical character recognition”. Press L in the text view to pick a language; “Auto” reads with up to four installed languages at once.",
                  "Текст распознаётся офлайн на всех языках, для которых в Windows установлен компонент OCR: обычно это языки самой Windows. Добавить язык: Параметры Windows → Время и язык → Язык и регион → нужный язык → «…» → Языковые параметры → «Оптическое распознавание символов». Клавиша L в режиме текста выбирает язык; «Авто» читает сразу на четырёх установленных языках.")))
              .Append("</p>");

            sb.Append("<h2>").Append(Esc(L.T("If the key does nothing", "Если клавиша не работает"))).Append("</h2><p>")
              .Append(Esc(L.T("Windows 11 gives PrtScr to the Snipping Tool. Turn it off in Windows Settings → Accessibility → Keyboard → “Use the Print screen key to open screen capture”, then open HyperShot Settings and press OK. Any other key can be chosen in Settings → General.",
                  "Windows 11 отдаёт PrtScr «Ножницам». Отключите это: Параметры Windows → Специальные возможности → Клавиатура → «Использовать клавишу Print Screen…», затем откройте настройки HyperShot и нажмите OK. Любую другую клавишу можно выбрать в «Настройки → Основные».")))
              .Append("</p><p class=\"sub\"><a href=\"https://github.com/ghost345/HyperShot\">github.com/ghost345/HyperShot</a></p>");
            sb.Append("</main></body></html>");
            return sb.ToString();
        }
    }
}
