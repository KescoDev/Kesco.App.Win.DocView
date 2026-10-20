# Построение битмапов миниатюр

Состояние кода: 20.10.2026, `codex/docview-rewrite`, включая сглаживание RGB TIFF и снимки архивных исходников в памяти.

Миниатюра строится по требованию видимой области. Сначала получается небольшой массив пикселей BGRA в `PageFrame`, затем из него создаётся неизменяемый WPF `BitmapSource`. Просмотр и редактор имеют разные управляющие цепочки, но используют общие декодеры и одинаковое преобразование в WPF-битмап. Основной механизм TIFF — Native.

## Общая схема

```mermaid
flowchart TD
    A[Прокрутка или изменение размеров панели] --> B[Определение видимых страниц]
    B --> C[Сохранение готовых строк и проверка кэша]
    C -->|Есть подходящий кадр| H[PageFrame: BGRA]
    C -->|Кадра нет| D[Последовательная очередь недостающих страниц]
    D --> E[Запрос Thumbnail в ImagingWorker]
    E --> V{Источник просмотра}
    V -->|Архивное изображение| M[Общий неизменяемый снимок в RAM]
    V -->|Редактор: собственный staging| F{Формат}
    M --> F
    F -->|TIFF| G1[Чтение полос или плиток и уменьшение]
    F -->|PDF| G2[PDFium: отрисовка сразу в целевой размер]
    G1 --> H
    G2 --> H
    H --> I[Кэш пикселей и обновление нужной строки]
    I --> J[ThumbnailBitmapCache57.Get]
    J --> K[BitmapSource.Create + Freeze]
    K --> L[Image.Source]
```

## Размеры и состав изображения

Архивный исходник — отдельный уровень памяти, не кеш распакованных страниц.
[SourceSnapshot.LoadFromWorkerAsync](../../src/DocView.Infrastructure/Content/SourceSnapshot.cs)
через одноразовый worker полностью читает сжатый TIFF/PDF в анонимную область
памяти и закрывает файл. При дальнейших миниатюрах и страницах
[ProcessPageRenderer](../../src/DocView.Infrastructure/Content/ProcessPageRenderer.cs)
передаёт только дескриптор для чтения и поколение снимка. Старому worker
не передаётся физический путь архива; ответ обязан подтвердить поколение.

Основной просмотр и Ctrl+W одного контекста используют общий снимок;
последний потребитель изображения освобождает его. Лимиты по умолчанию —
512 МиБ суммарно и 256 МиБ на исходник, без дискового вытеснения.
[TiffPreviewDirectories](../../src/DocView.Imaging/Tiff/TiffPreviewDirectories.cs)
сохраняет только смещения IFD, не разбирая теги соседних страниц;
[ReadOnlyPdfSession](../../src/DocView.Imaging/Rendering/PageDecoder.PdfSession.cs)
сохраняет один разобранный PDF с чтением из текущего снимка через callback.
Редакторские staging/journal и строгий путь сохранения этим механизмом не заменены.

- [ThumbnailProfile](../../src/DocView.Application/Content/ThumbnailProfile.cs#L4): границы растра **110×110 пикселей**, кэш **64 МиБ / 1024 записи**. Пропорции сохраняются: 1653×2338 превращается в 77×110, а не растягивается в квадрат.
- [PageProtocol.Fit](../../src/DocView.Imaging.Contracts/Rendering/PageProtocol.cs#L114) вычисляет фактический размер. Размер рамки и размер растрового содержимого — разные величины.
- [ThumbnailVisuals.Apply / ApplyTile](../../src/DocView.Presentation.Wpf/Content/ThumbnailVisuals.cs#L24): область изображения 110×110, плитка 126×142; общий стиль и размещение используются в обеих панелях.
- Назначение `Thumbnail` означает основу страницы без отдельных аннотаций, подписей и штампов. Уже записанные в пиксели TIFF или основное содержимое PDF отметки остаются частью основы. Редактор учитывает физические преобразования страницы, например поворот, обрезку и цветовой режим.

## Окно просмотра

| Шаг | Метод и действие |
|---|---|
| Видимая область | [ThumbnailLane.QueueViewport](../../src/DocView.Presentation.Wpf/Content/ThumbnailLane.cs#L139) выбирает фактически созданные видимые контейнеры, не более 128. Одинаковая геометрия не создаёт повторный запрос. Очередь ёмкостью один сохраняет последнее требование. |
| Передача запроса | [ThumbnailLane.ApplyViewportAsync](../../src/DocView.Presentation.Wpf/Content/ThumbnailLane.cs#L172) добавляет не более двух следующих страниц для предварительной загрузки и вызывает [PreviewViewModel.LoadThumbnailsAsync](../../src/DocView.Presentation.Core/PreviewViewModel/PreviewViewModel.Session.cs#L19). |
| Сохранение готового | [ViewportThumbnailViewModel.SetViewportAsync](../../src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs#L120) оставляет подходящие строки и текущую работу, восстанавливает кадры из кэша. Отменяет чтение, если страница или источник больше не нужны. |
| Загрузка недостающего | [ViewportThumbnailViewModel.PumpAsync](../../src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs#L201) последовательно загружает видимые страницы, затем предварительные. Не создаёт задачу декодирования для каждой страницы документа. |
| Кэш и поворот | [ViewportThumbnailViewModel.Load / TryCachedFrame](../../src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs#L265) ищет каноническую миниатюру в сохранённой ориентации. Дополнительный поворот получается из неё, а не из уже уменьшенного повёрнутого результата. Это исключает накопление потерь при поворотах. |
| Получение основы | [DocumentContentCatalog.RenderThumbnailAsync](../../src/DocView.Application/Content/ThumbnailImageLoad.cs#L124) задаёт размер, поворот и назначение, проверяет полученный кадр. [DocumentSessionRegistry.RenderThumbnailAsync](../../src/DocView.Application/Content/DocumentSessionRegistry.cs#L169) ограничивает общую работу декодеров и связывает срок жизни запроса с сеансом. |
| Межпроцессный вызов | [ProcessPageRenderer.RenderThumbnailAsync / RenderRegionCoreAsync](../../src/DocView.Infrastructure/Content/ProcessPageRenderer.cs#L52) формирует `PageRequest` для архивной копии с `Purpose=Thumbnail`. Постоянный рабочий процесс принимает запрос и возвращает заголовок с массивом пикселей. |
| Показ | [PageThumbnail.Apply](../../src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs#L27) обновляет нужную строку. Привязка [ThumbnailLane.FrameConverter.Convert](../../src/DocView.Presentation.Wpf/Content/ThumbnailLane.cs#L244) получает WPF-битмап через общий кэш. |

Сведения об изображении подготавливаются отдельно от прокрутки: [PrepareThumbnailsAsync](../../src/DocView.Application/Content/DocumentContentCatalog.Display59.cs#L17) объединяет одновременное ожидание одной загрузки; [LoadDisplaySourceAsync](../../src/DocView.Application/Content/ThumbnailImageLoad.cs#L54) проверяет доступ, версию и копии, загружает повороты. В основном SQL-пути все повороты читаются при загрузке изображения. Поэтому обычное переключение страниц, восстановление миниатюры из кэша и прокрутка не требуют повторного чтения этих данных из БД. [PrepareThumbnailRotationsAsync](../../src/DocView.Application/Content/ThumbnailImageLoad.cs#L94) сразу возвращает результат, когда повороты уже подготовлены.

## Редактор изображений

1. [EditorThumbnailLane.VisiblePages](../../src/DocView.Presentation.Wpf/DocumentEditor/EditorThumbnailLane.cs#L56) получает идентификаторы видимых страниц. [DocumentEditorSurface.Demand](../../src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.cs#L293) передаёт их координатору [EditorViewportLoadCoordinator](../../src/DocView.Presentation.Core/DocumentEditorViewModel/EditorViewportLoadCoordinator.cs).
2. [DocumentEditorViewModel.SetThumbnailViewportCore](../../src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Thumbnails.cs#L44) сохраняет подходящие готовые строки по физической идентичности страницы. Здесь не более 128 страниц, без предварительной загрузки соседей.
3. [EditorThumbnailWork.PumpAsync](../../src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Thumbnails.cs#L194) сначала выполняет `PrepareEditingThumbnails`, затем `RenderEditingPage` с размером 110×110, скрытыми аннотациями и назначением `Thumbnail`. Работа последовательна; устаревший результат не принимается.
4. [DocumentEditingSession.RenderAsync](../../src/DocView.Application/DocumentEditingSession/DocumentEditingSession.cs#L327) проверяет [EditingRenditionCache.Capture / TryGet](../../src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs#L34). Ключ миниатюры зависит от артефакта, исходной страницы, геометрии, преобразований, обрезки, включения и цветового режима. Общая ревизия графа и отдельные аннотации в этот ключ не входят.
5. При отсутствии кадра вызывается [ProcessEditingArtifactProvider.RenderThumbnailAsync](../../src/DocView.Infrastructure/ProcessEditingArtifactProvider/ProcessEditingArtifactProvider.cs#L175). [EditingWorkerTransport.RenderAsync](../../src/DocView.Infrastructure/EditingWorkerTransport/EditingWorkerTransport.cs#L56) направляет миниатюру в постоянный сеанс декодера, без запуска нового процесса на каждую страницу.
6. Полученный `PageFrame` сохраняется для нужной строки. [EditorThumbnailLane.PageItem.Refresh](../../src/DocView.Presentation.Wpf/DocumentEditor/EditorThumbnailLane.cs#L208) меняет `Image.Source`, только если изменился отображаемый кадр, и использует тот же `ThumbnailBitmapCache57`.

Изменение текущей страницы не должно обнулять весь список. Это обеспечивается [BasePageEquals](../../src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Thumbnails.cs#L123), сохранением готовых строк и ключами основы. Изменение отдельной аннотации само по себе не меняет базовую миниатюру.

## Декодер и сглаживание

[Цикл ImagingWorker](../../src/DocView.Imaging.Worker/Program.cs#L49) вызывает [PageDecoder.Render](../../src/DocView.Imaging/Rendering/PageDecoder.cs#L27). Декодер проверяет запрос и исходный файл, выбирает обработчик формата, возвращает BGRA, размеры, число страниц и сведения для проверки источника. Запрос миниатюры не передаёт план отдельных аннотаций.

### TIFF

[TiffPageDecoder.Render](../../src/DocView.Imaging/Tiff/TiffPageDecoder.cs#L15) открывает нужную директорию TIFF, читает геометрию и ориентацию, вычисляет конечный размер. Обработка идёт в порядке исходных полос или плиток; многократное распаковывание полос из-за повёрнутого обхода не требуется.

Для уменьшения серых TIFF и подходящих RGB8-миниатюр используется усреднение по площади:

1. [TiffNativeSamples.BorrowForCoverage](../../src/DocView.Imaging/Tiff/TiffNativeSamples.cs#L47) проверяет пригодность исходных отсчётов. RGB допускается только для миниатюр; неподходящие цветовые преобразования, прозрачность и ограничения блоков направляют обработку на прежний путь.
2. [TiffNativeSamples.VisitBlocks](../../src/DocView.Imaging/Tiff/TiffNativeSamples.cs#L60) передаёт нужные декодированные блоки обработчику.
3. [GrayAreaCoverage.AddBlock / AddRgbBlock](../../src/DocView.Imaging/Tiff/GrayAreaCoverage.cs#L29) суммирует вклад каждого исходного пикселя по площади перекрытия с выходным. Тонкие линии не исчезают между четырьмя точками билинейной выборки. Цветные остатки выделяются только при наличии цветных отсчётов.
4. [GrayAreaCoverage.CopyTo](../../src/DocView.Imaging/Tiff/GrayAreaCoverage.cs#L56) записывает небольшой выходной BGRA-массив. Полный исходный BGRA для этого пути не создаётся.
5. `TiffPageDecoder.Render` применяет ориентацию и требуемый поворот к уменьшенному растру. При неподходящем источнике используется существующий проверенный путь чтения; частично заполненный накопитель усреднения не выдаётся за готовый кадр.

Масштаб 1:1 обходится без интерполяции. Остальные неподходящие для усреднения варианты сохраняют прежний алгоритм. Восстановленные пропуски TIFF остаются белыми, признак неполного растра передаётся в результате.

### PDF

[PageDecoder.RenderPdf](../../src/DocView.Imaging/Rendering/PageDecoder.cs#L141) загружает нужную страницу PDFium, вычисляет размер через `PageProtocol.Fit` и вызывает `FPDF_RenderPageBitmap` сразу для небольшого выходного BGRA. Полный экранный кадр предварительно не строится. Для `Thumbnail` отдельные аннотации и отображение полей формы не включаются; основное содержимое PDF сохраняется.

## Кэши и создание WPF-битмапа

| Уровень | Что хранится |
|---|---|
| Просмотр: [DocumentRenditionCache](../../src/DocView.Application/Content/DocumentRenditionCache.cs) | Ограниченный LRU с неизменными `PageFrame`; ключ включает контекст доступа, изображение, страницу, размер, поворот и назначение. |
| Редактор: [EditingRenditionCache](../../src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs) | Отдельная ограниченная группа миниатюр; её ключ не зависит от общей ревизии аннотаций. |
| WPF: [ThumbnailBitmapCache57.Get](../../src/DocView.Presentation.Wpf/Content/ThumbnailBitmapCache57.cs#L15) | Слабое соответствие `PageFrame → BitmapSource`. Повторная привязка того же кадра не создаёт новый битмап. Таблица не удерживает вытесненные кадры. |

При первом показе `Get` вызывает `BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, …, pixels, width * 4)` и `Freeze()`. Здесь **96 DPI — параметры WPF-битмапа**, а не изменение разрешения исходного файла. Затем `Image` вписывает его в общую область с `Stretch.Uniform`.

Кэш полных страниц и кэш миниатюр — разные хранилища. Переключатель FullPageCache не отключает повторное использование миниатюр. LRU — правило вытеснения редко использовавшихся записей, а не отдельный тип изображения.

## Что проверять при изменениях

- Прокрутка обратно должна использовать сохранённые кадры; изменение ширины панели меняет размещение плиток, а не размер запроса 110×110.
- Новое требование видимой области сохраняет нужную незавершённую страницу и отменяет только утратившую актуальность работу.
- Поворот одной страницы не сбрасывает остальные; повторные повороты не уменьшают уже уменьшенный производный кадр снова.
- При смене источника старый результат не должен попадать в новые строки.
- Ошибка одной страницы не стирает исправные соседние миниатюры. Повтор временной ошибки требует нового требования после установленной паузы; таймер постоянного повторного декодирования отсутствует.

Измерения качества и времени на 100-страничном TIFF: [отчёт](../audits/rgb-thumbnail-quality-2026-10-19/report.md). Проверки усреднения: [TiffRgbCoverageTests](../../tests/DocView.Tests/Imaging/TiffBackends/TiffRgbCoverageTests.cs).
