# Microsoft Store listing

Text for the Store listing in Partner Center (Apps and games → HyperShot → Store listings), one section per
language. The app's interface has the same 14 languages, so every listing describes what the user will see.

Field limits in Partner Center: description up to 10,000 characters; up to 20 product features of 200
characters each; up to 7 search terms of 30 characters each (21 words in total); screenshot captions up to 200
characters.

## Screenshots

3840 × 2160 PNG (the Store recommends 4K; anything from 1366 × 768 is accepted). Upload them in this order.
English screenshots can be used for every language that has no screenshots of its own.

| File | Caption (English) | Подпись (русский) |
|---|---|---|
| `screenshots/<lang>/01-markup.png` | Select a region and mark it up: arrows that bend, frames, text, highlighter, blur for private data. | Выделите область и разметьте её: изгибаемые стрелки, рамки, текст, маркер, размытие для личных данных. |
| `screenshots/<lang>/02-text.png` | Recognise text right on the screenshot and copy any part of it. Works offline. | Распознавайте текст прямо на снимке и копируйте любую его часть. Работает без интернета. |
| `screenshots/<lang>/03-video.png` | Record a video of any region, with system sound and microphone. | Записывайте видео любой области со звуком системы и микрофона. |
| `screenshots/<lang>/04-help.png` | Every key is explained in the built-in guide, in your language. | Все клавиши описаны во встроенной справке на вашем языке. |

The screenshots are made from the real drawing code (see the harness note at the end of this file).

## Other things the submission needs

- **Privacy policy URL.** Required because HyperShot can use the network (optional online recognition and
  translation with the user's own keys, image search). The policy should say: nothing is sent anywhere by
  default; online recognition sends the selected region to Google, translation sends only the text to the
  chosen service, image search uploads the screenshot to the chosen search engine, and only when the user asks.
  No accounts, no analytics.
- **Category:** Productivity (or Utilities & tools). **Age rating:** questionnaire, no user-generated content
  sharing, so it comes out as 3+ / Everyone.
- **Package:** the Inno Setup installer from the Installer workflow can be submitted as an EXE app.
  The Store asks for a silent switch (`/VERYSILENT /SUPPRESSMSGBOXES`), a versioned HTTPS link to the file that
  never changes (a GitHub Release asset works), and the installer signed with a code-signing certificate
  that chains to a Microsoft-trusted root. The installer is not signed yet; the alternative is an MSIX
  package, which the Store signs itself.

---

## English (en-US)

**Product name:** HyperShot

**Short description:** Screenshots with markup, text recognition and screen video — fast, offline, in the tray.

**Description:**

HyperShot is a small screenshot tool that lives in the tray. Press PrtScr, select a region, and you can mark it up, copy it, save it, recognise the text on it or record a video of it.

Markup that stays editable. Arrows and lines bend with their middle handle, frames, ellipses, a straight highlighter and text that rotates. Every shape can be moved and reshaped after you draw it. Hide private data with blur, pixelation, a black bar or frosted glass.

Text recognition that works offline. Ctrl+PrtScr turns any region into text: it is copied right away and shown over the screenshot, so you can select and copy just the part you need. HyperShot uses the recognition built into Windows for every language you have installed, together with a neural engine for English and Russian, and picks the best reading word by word. Optional online recognition (Google Cloud Vision, including handwriting) and translation (Google, DeepL or Claude) work with your own keys.

Screen video in two keystrokes. Shift+PrtScr records a region to MP4 with system sound and microphone. The video goes to the clipboard, ready to paste into a chat.

Light and dark themes, 14 interface languages, any hotkeys, and a short built-in guide.

**Product features:**

- Region screenshots with PrtScr or a click on the tray icon
- Editable arrows, lines, frames, ellipses, pen, highlighter and rotatable text
- Blur, pixelate, black bar or frosted glass to hide private data
- Offline text recognition in every OCR language installed in Windows
- Copy all recognised text or just the part you select
- Optional online recognition and translation with your own API keys
- Region video recording to MP4 with system sound and microphone
- Search by image: Google Lens, Bing, Yandex, TinEye
- Light and dark themes, 14 interface languages
- No account, no ads, nothing is sent anywhere unless you ask

**Search terms:** screenshot, OCR, text recognition, screen recorder, annotate, snipping tool, screen capture

---

## Русский (ru-RU)

**Название:** HyperShot

**Краткое описание:** Снимки экрана с разметкой, распознавание текста и видео с экрана — быстро, без интернета, из трея.

**Описание:**

HyperShot — небольшая программа для снимков экрана, которая живёт в трее. Нажмите PrtScr, выделите область — и её можно разметить, скопировать, сохранить, распознать на ней текст или записать с неё видео.

Разметка, которую можно править. Стрелки и линии изгибаются за средний кружок, есть рамки, эллипсы, прямой маркер и текст, который поворачивается. Любую фигуру можно сдвинуть и изменить уже после рисования. Личные данные скрываются размытием, пикселизацией, чёрной плашкой или матовым стеклом.

Распознавание текста без интернета. Ctrl+PrtScr превращает любую область в текст: он сразу копируется и показывается поверх снимка, так что можно выделить и скопировать только нужную часть. HyperShot использует встроенное в Windows распознавание на всех установленных языках вместе с нейросетевым движком для русского и английского и выбирает лучший вариант для каждого слова. Онлайн-распознавание (Google Cloud Vision, в том числе рукописного текста) и перевод (Google, DeepL или Claude) работают по желанию, с вашими ключами.

Видео с экрана в два нажатия. Shift+PrtScr записывает область в MP4 со звуком системы и микрофона. Видео сразу попадает в буфер обмена — его можно вставить в чат.

Светлая и тёмная темы, 14 языков интерфейса, любые горячие клавиши и короткая встроенная справка.

**Возможности:**

- Снимок области по PrtScr или клику по значку в трее
- Редактируемые стрелки, линии, рамки, эллипсы, перо, маркер и поворачиваемый текст
- Размытие, пикселизация, чёрная плашка или матовое стекло для личных данных
- Распознавание текста без интернета на всех OCR-языках, установленных в Windows
- Копирование всего распознанного текста или только выделенной части
- Онлайн-распознавание и перевод по желанию, с вашими ключами API
- Запись видео области в MP4 со звуком системы и микрофона
- Поиск по картинке: Google Lens, Bing, Яндекс, TinEye
- Светлая и тёмная темы, 14 языков интерфейса
- Без учётной записи и рекламы, ничего не отправляется без вашей команды

**Ключевые слова:** скриншот, снимок экрана, распознавание текста, OCR, запись экрана, ножницы, разметка

---

## Українська (uk-UA)

**Короткий опис:** Знімки екрана з розміткою, розпізнавання тексту й відео з екрана — швидко, офлайн, із трею.

**Опис:**

HyperShot — невелика програма для знімків екрана, яка живе в треї. Натисніть PrtScr, виділіть область — і її можна розмітити, скопіювати, зберегти, розпізнати на ній текст або записати з неї відео.

Розмітка, яку можна редагувати: стрілки й лінії згинаються, є рамки, еліпси, маркер і текст, що повертається. Особисті дані ховаються розмиттям, пікселізацією, чорною плашкою або матовим склом.

Розпізнавання тексту без інтернету: Ctrl+PrtScr перетворює область на текст, який одразу копіюється й показується поверх знімка. Використовується вбудоване в Windows розпізнавання всіма встановленими мовами. Онлайн-розпізнавання й переклад — за бажанням, із вашими ключами.

Відео з екрана: Shift+PrtScr записує область у MP4 зі звуком системи й мікрофона, відео одразу в буфері обміну. Світла й темна теми, 14 мов інтерфейсу.

**Можливості:**

- Знімок області за PrtScr або кліком по значку в треї
- Редаговані стрілки, лінії, рамки, еліпси, маркер і текст
- Розмиття й пікселізація для особистих даних
- Офлайн-розпізнавання тексту всіма OCR-мовами Windows
- Запис відео області в MP4 зі звуком
- Світла й темна теми, 14 мов інтерфейсу

**Ключові слова:** скриншот, знімок екрана, розпізнавання тексту, OCR, запис екрана, розмітка

---

## Deutsch (de-DE)

**Kurzbeschreibung:** Screenshots mit Markierungen, Texterkennung und Bildschirmvideo — schnell, offline, im Infobereich.

**Beschreibung:**

HyperShot ist ein kleines Screenshot-Werkzeug im Infobereich. Druck-Taste drücken, Bereich auswählen — dann können Sie ihn markieren, kopieren, speichern, den Text darauf erkennen oder ein Video davon aufnehmen.

Markierungen, die bearbeitbar bleiben: Pfeile und Linien lassen sich biegen, dazu Rahmen, Ellipsen, Textmarker und drehbarer Text. Private Daten verbergen Sie mit Weichzeichnen, Verpixeln, schwarzem Balken oder Milchglas.

Texterkennung ohne Internet: Strg+Druck macht jeden Bereich zu Text, der sofort kopiert und über dem Screenshot angezeigt wird. Genutzt wird die in Windows integrierte Erkennung für alle installierten Sprachen. Online-Erkennung und Übersetzung sind optional und laufen mit Ihren eigenen Schlüsseln.

Bildschirmvideo: Umschalt+Druck nimmt einen Bereich als MP4 mit Systemton und Mikrofon auf, das Video liegt gleich in der Zwischenablage. Helles und dunkles Design, 14 Sprachen.

**Produktmerkmale:**

- Bereichs-Screenshots mit der Druck-Taste oder per Klick auf das Symbol
- Bearbeitbare Pfeile, Linien, Rahmen, Ellipsen, Textmarker und Text
- Weichzeichnen und Verpixeln für private Daten
- Offline-Texterkennung in allen OCR-Sprachen von Windows
- Bereichsvideo als MP4 mit Ton
- Helles und dunkles Design, 14 Sprachen

**Suchbegriffe:** Screenshot, Bildschirmfoto, Texterkennung, OCR, Bildschirmaufnahme, Markieren

---

## Français (fr-FR)

**Description courte :** Captures annotées, reconnaissance de texte et vidéo d’écran — rapide, hors ligne, depuis la zone de notification.

**Description :**

HyperShot est un petit outil de capture d’écran qui vit dans la zone de notification. Appuyez sur Impr. écran, sélectionnez une zone : vous pouvez l’annoter, la copier, l’enregistrer, reconnaître son texte ou en enregistrer une vidéo.

Des annotations qui restent modifiables : flèches et lignes que l’on courbe, cadres, ellipses, surligneur et texte orientable. Masquez les données privées par flou, pixellisation, barre noire ou verre dépoli.

Reconnaissance de texte hors ligne : Ctrl+Impr. écran transforme une zone en texte, copié aussitôt et affiché sur la capture. HyperShot utilise la reconnaissance intégrée à Windows pour toutes les langues installées. La reconnaissance en ligne et la traduction sont facultatives, avec vos propres clés.

Vidéo d’écran : Maj+Impr. écran enregistre une zone en MP4 avec le son système et le micro, et la vidéo est déjà dans le presse-papiers. Thèmes clair et sombre, 14 langues.

**Fonctionnalités :**

- Capture de zone avec Impr. écran ou un clic sur l’icône
- Flèches, lignes, cadres, ellipses, surligneur et texte modifiables
- Flou et pixellisation pour les données privées
- Reconnaissance de texte hors ligne dans toutes les langues OCR de Windows
- Vidéo de zone en MP4 avec le son
- Thèmes clair et sombre, 14 langues

**Mots-clés :** capture d’écran, OCR, reconnaissance de texte, enregistreur d’écran, annotation

---

## Español (es-ES)

**Descripción breve:** Capturas con anotaciones, reconocimiento de texto y vídeo de pantalla — rápido, sin conexión, desde la bandeja.

**Descripción:**

HyperShot es una pequeña herramienta de capturas que vive en la bandeja. Pulse ImprPant, seleccione un área y podrá anotarla, copiarla, guardarla, reconocer su texto o grabar un vídeo de ella.

Anotaciones que siguen siendo editables: flechas y líneas que se curvan, marcos, elipses, resaltador y texto que gira. Oculte datos privados con desenfoque, pixelado, barra negra o vidrio esmerilado.

Reconocimiento de texto sin conexión: Ctrl+ImprPant convierte un área en texto, que se copia al instante y se muestra sobre la captura. HyperShot usa el reconocimiento integrado en Windows para todos los idiomas instalados. El reconocimiento en línea y la traducción son opcionales, con sus propias claves.

Vídeo de pantalla: Mayús+ImprPant graba un área en MP4 con el sonido del sistema y el micrófono, y el vídeo queda en el portapapeles. Temas claro y oscuro, 14 idiomas.

**Características:**

- Capturas de área con ImprPant o un clic en el icono
- Flechas, líneas, marcos, elipses, resaltador y texto editables
- Desenfoque y pixelado para datos privados
- Reconocimiento de texto sin conexión en todos los idiomas OCR de Windows
- Vídeo de área en MP4 con sonido
- Temas claro y oscuro, 14 idiomas

**Términos de búsqueda:** captura de pantalla, OCR, reconocimiento de texto, grabador de pantalla, anotar

---

## Italiano (it-IT)

**Descrizione breve:** Screenshot con annotazioni, riconoscimento del testo e video dello schermo — veloce, offline, dall’area di notifica.

**Descrizione:**

HyperShot è un piccolo strumento per screenshot che vive nell’area di notifica. Premi Stamp, seleziona un’area e potrai annotarla, copiarla, salvarla, riconoscerne il testo o registrarne un video.

Annotazioni sempre modificabili: frecce e linee che si curvano, cornici, ellissi, evidenziatore e testo ruotabile. Nascondi i dati privati con sfocatura, pixel, barra nera o vetro smerigliato.

Riconoscimento del testo offline: Ctrl+Stamp trasforma un’area in testo, copiato subito e mostrato sopra lo screenshot. HyperShot usa il riconoscimento integrato in Windows per tutte le lingue installate. Riconoscimento online e traduzione sono facoltativi, con le tue chiavi.

Video dello schermo: Maiusc+Stamp registra un’area in MP4 con audio di sistema e microfono, e il video è già negli appunti. Temi chiaro e scuro, 14 lingue.

**Funzionalità:**

- Screenshot di un’area con Stamp o un clic sull’icona
- Frecce, linee, cornici, ellissi, evidenziatore e testo modificabili
- Sfocatura e pixel per i dati privati
- Riconoscimento del testo offline in tutte le lingue OCR di Windows
- Video di un’area in MP4 con audio
- Temi chiaro e scuro, 14 lingue

**Termini di ricerca:** screenshot, OCR, riconoscimento testo, registratore schermo, annotazioni

---

## Português (pt-BR)

**Descrição curta:** Capturas com anotações, reconhecimento de texto e vídeo da tela — rápido, offline, na bandeja.

**Descrição:**

O HyperShot é uma pequena ferramenta de captura de tela que fica na bandeja. Pressione PrtScr, selecione uma área e você pode anotá-la, copiá-la, salvá-la, reconhecer o texto dela ou gravar um vídeo.

Anotações que continuam editáveis: setas e linhas que se curvam, molduras, elipses, marca-texto e texto que gira. Oculte dados privados com desfoque, pixelização, barra preta ou vidro fosco.

Reconhecimento de texto offline: Ctrl+PrtScr transforma uma área em texto, copiado na hora e mostrado sobre a captura. O HyperShot usa o reconhecimento integrado ao Windows para todos os idiomas instalados. Reconhecimento online e tradução são opcionais, com suas próprias chaves.

Vídeo da tela: Shift+PrtScr grava uma área em MP4 com o som do sistema e o microfone, e o vídeo já vai para a área de transferência. Temas claro e escuro, 14 idiomas.

**Recursos:**

- Captura de área com PrtScr ou um clique no ícone
- Setas, linhas, molduras, elipses, marca-texto e texto editáveis
- Desfoque e pixelização para dados privados
- Reconhecimento de texto offline em todos os idiomas OCR do Windows
- Vídeo de área em MP4 com som
- Temas claro e escuro, 14 idiomas

**Termos de pesquisa:** captura de tela, print, OCR, reconhecimento de texto, gravador de tela, anotação

---

## Polski (pl-PL)

**Krótki opis:** Zrzuty ekranu z adnotacjami, rozpoznawanie tekstu i nagrywanie ekranu — szybko, offline, z zasobnika.

**Opis:**

HyperShot to małe narzędzie do zrzutów ekranu, które mieszka w zasobniku. Naciśnij PrtScr, zaznacz obszar — i możesz go opisać, skopiować, zapisać, rozpoznać na nim tekst albo nagrać z niego wideo.

Adnotacje, które można poprawiać: strzałki i linie, które się wyginają, ramki, elipsy, zakreślacz i obracany tekst. Prywatne dane ukryjesz rozmyciem, pikselizacją, czarnym paskiem lub matowym szkłem.

Rozpoznawanie tekstu offline: Ctrl+PrtScr zamienia obszar w tekst, który od razu trafia do schowka i pojawia się na zrzucie. HyperShot korzysta z rozpoznawania wbudowanego w Windows we wszystkich zainstalowanych językach. Rozpoznawanie online i tłumaczenie są opcjonalne, z własnymi kluczami.

Nagrywanie ekranu: Shift+PrtScr nagrywa obszar do MP4 z dźwiękiem systemu i mikrofonem, a wideo jest od razu w schowku. Jasny i ciemny motyw, 14 języków.

**Funkcje:**

- Zrzut obszaru klawiszem PrtScr lub kliknięciem ikony
- Edytowalne strzałki, linie, ramki, elipsy, zakreślacz i tekst
- Rozmycie i pikselizacja dla prywatnych danych
- Rozpoznawanie tekstu offline we wszystkich językach OCR Windows
- Nagrywanie obszaru do MP4 z dźwiękiem
- Jasny i ciemny motyw, 14 języków

**Słowa kluczowe:** zrzut ekranu, OCR, rozpoznawanie tekstu, nagrywanie ekranu, adnotacje

---

## Nederlands (nl-NL)

**Korte beschrijving:** Schermafbeeldingen met markeringen, tekstherkenning en schermvideo — snel, offline, vanuit het systeemvak.

**Beschrijving:**

HyperShot is een klein hulpmiddel voor schermafbeeldingen dat in het systeemvak woont. Druk op PrtScr, selecteer een gebied en u kunt het markeren, kopiëren, opslaan, de tekst erop herkennen of er een video van opnemen.

Markeringen die bewerkbaar blijven: pijlen en lijnen die buigen, kaders, ellipsen, markeerstift en draaibare tekst. Verberg privégegevens met vervagen, pixelen, een zwarte balk of matglas.

Tekstherkenning zonder internet: Ctrl+PrtScr maakt van een gebied tekst, die meteen wordt gekopieerd en over de schermafbeelding wordt getoond. HyperShot gebruikt de herkenning van Windows voor alle geïnstalleerde talen. Online herkenning en vertaling zijn optioneel, met uw eigen sleutels.

Schermvideo: Shift+PrtScr neemt een gebied op als MP4 met systeemgeluid en microfoon, en de video staat meteen op het klembord. Licht en donker thema, 14 talen.

**Productfuncties:**

- Schermafbeelding van een gebied met PrtScr of een klik op het pictogram
- Bewerkbare pijlen, lijnen, kaders, ellipsen, markeerstift en tekst
- Vervagen en pixelen voor privégegevens
- Offline tekstherkenning in alle OCR-talen van Windows
- Video van een gebied als MP4 met geluid
- Licht en donker thema, 14 talen

**Zoektermen:** schermafbeelding, screenshot, OCR, tekstherkenning, schermopname, markeren

---

## Türkçe (tr-TR)

**Kısa açıklama:** İşaretlemeli ekran görüntüleri, metin tanıma ve ekran videosu — hızlı, çevrimdışı, bildirim alanından.

**Açıklama:**

HyperShot, bildirim alanında yaşayan küçük bir ekran görüntüsü aracıdır. PrtScr'ye basın, bir alan seçin; ardından onu işaretleyebilir, kopyalayabilir, kaydedebilir, üzerindeki metni tanıyabilir veya videosunu kaydedebilirsiniz.

Düzenlenebilir işaretlemeler: bükülebilen oklar ve çizgiler, çerçeveler, elipsler, fosforlu kalem ve döndürülebilen metin. Kişisel verileri bulanıklaştırma, pikselleştirme, siyah şerit veya buzlu camla gizleyin.

Çevrimdışı metin tanıma: Ctrl+PrtScr bir alanı metne çevirir; metin hemen kopyalanır ve ekran görüntüsünün üzerinde gösterilir. HyperShot, Windows'un yerleşik tanımasını yüklü tüm dillerde kullanır. Çevrimiçi tanıma ve çeviri isteğe bağlıdır, kendi anahtarlarınızla çalışır.

Ekran videosu: Shift+PrtScr bir alanı sistem sesi ve mikrofonla MP4 olarak kaydeder, video hemen panoya gelir. Açık ve koyu tema, 14 dil.

**Özellikler:**

- PrtScr veya simgeye tıklayarak alan ekran görüntüsü
- Düzenlenebilir ok, çizgi, çerçeve, elips, fosforlu kalem ve metin
- Kişisel veriler için bulanıklaştırma ve pikselleştirme
- Windows'un tüm OCR dillerinde çevrimdışı metin tanıma
- Sesli MP4 alan videosu
- Açık ve koyu tema, 14 dil

**Arama terimleri:** ekran görüntüsü, OCR, metin tanıma, ekran kaydı, işaretleme

---

## 简体中文 (zh-CN)

**简短说明：** 带标注的截图、文字识别和屏幕录像 — 快速、离线、常驻托盘。

**说明：**

HyperShot 是一款常驻托盘的小巧截图工具。按下 PrtScr，选择区域，即可标注、复制、保存、识别其中的文字或录制视频。

标注随时可改：可弯曲的箭头和直线、矩形、椭圆、荧光笔和可旋转的文字。用模糊、像素化、黑条或毛玻璃隐藏隐私信息。

离线文字识别：Ctrl+PrtScr 将区域转为文字，立即复制并显示在截图上。HyperShot 使用 Windows 内置的识别功能，支持所有已安装的语言。在线识别和翻译为可选功能，使用你自己的密钥。

屏幕录像：Shift+PrtScr 将区域录制为带系统声音和麦克风的 MP4，视频直接放入剪贴板。支持浅色和深色主题、14 种界面语言。

**产品功能：**

- 按 PrtScr 或单击托盘图标截取区域
- 可编辑的箭头、直线、矩形、椭圆、荧光笔和文字
- 用模糊和像素化隐藏隐私信息
- 支持 Windows 所有 OCR 语言的离线文字识别
- 带声音的区域 MP4 录像
- 浅色和深色主题，14 种语言

**搜索词：** 截图, 屏幕截图, OCR, 文字识别, 录屏, 标注

---

## 日本語 (ja-JP)

**短い説明：** 注釈付きスクリーンショット、テキスト認識、画面録画 — 高速、オフライン、通知領域から。

**説明：**

HyperShot は通知領域に常駐する小さなスクリーンショットツールです。PrtScr を押して範囲を選ぶと、注釈を付ける、コピーする、保存する、文字を認識する、録画することができます。

あとから編集できる注釈：曲げられる矢印と直線、四角形、楕円、蛍光ペン、回転できるテキスト。個人情報はぼかし、モザイク、黒帯、すりガラスで隠せます。

オフラインのテキスト認識：Ctrl+PrtScr で範囲をテキストにし、すぐにコピーしてスクリーンショットの上に表示します。Windows に組み込まれた認識機能を、インストール済みのすべての言語で使います。オンライン認識と翻訳は任意で、ご自身のキーで動作します。

画面録画：Shift+PrtScr で範囲をシステム音声とマイク付きの MP4 に録画し、動画はそのままクリップボードへ。ライト/ダークテーマ、14 言語に対応。

**製品の特長：**

- PrtScr またはアイコンのクリックで範囲をキャプチャ
- 編集できる矢印、直線、四角形、楕円、蛍光ペン、テキスト
- 個人情報を隠すぼかしとモザイク
- Windows のすべての OCR 言語でオフライン認識
- 音声付きの範囲録画（MP4）
- ライト/ダークテーマ、14 言語

**検索語句：** スクリーンショット, OCR, 文字認識, 画面録画, 注釈, キャプチャ

---

## 한국어 (ko-KR)

**짧은 설명:** 주석을 넣는 스크린샷, 텍스트 인식, 화면 녹화 — 빠르고, 오프라인으로, 알림 영역에서.

**설명:**

HyperShot은 알림 영역에 있는 작은 스크린샷 도구입니다. PrtScr를 누르고 영역을 선택하면 주석을 넣고, 복사하고, 저장하고, 텍스트를 인식하거나 동영상으로 녹화할 수 있습니다.

언제든 고칠 수 있는 주석: 구부릴 수 있는 화살표와 선, 사각형, 타원, 형광펜, 회전하는 텍스트. 개인 정보는 흐림, 모자이크, 검은 막대, 젖빛 유리로 가립니다.

오프라인 텍스트 인식: Ctrl+PrtScr로 영역을 텍스트로 바꾸면 바로 복사되고 스크린샷 위에 표시됩니다. Windows에 내장된 인식 기능을 설치된 모든 언어로 사용합니다. 온라인 인식과 번역은 선택 사항이며 본인의 키로 작동합니다.

화면 녹화: Shift+PrtScr로 영역을 시스템 소리와 마이크가 포함된 MP4로 녹화하고, 동영상은 바로 클립보드에 들어갑니다. 밝은/어두운 테마, 14개 언어.

**제품 기능:**

- PrtScr 또는 아이콘 클릭으로 영역 캡처
- 편집 가능한 화살표, 선, 사각형, 타원, 형광펜, 텍스트
- 개인 정보를 가리는 흐림과 모자이크
- Windows의 모든 OCR 언어로 오프라인 텍스트 인식
- 소리가 포함된 영역 MP4 녹화
- 밝은/어두운 테마, 14개 언어

**검색어:** 스크린샷, 화면 캡처, OCR, 텍스트 인식, 화면 녹화, 주석

---

## How the screenshots were made

The pictures are rendered by the app's own drawing code (`CaptureOverlay.DebugSetup`, `DebugShowText`,
`DebugRender`) on Linux with Mono and Xvfb at 300 % scale over a mock web page rendered by Chromium; the
text view gets word boxes measured in that page. The help page is `Help.Build` opened in Chromium. On Windows
the same views look the same, with Segoe UI instead of its metric twin Selawik.
