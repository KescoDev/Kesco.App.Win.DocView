# B12 — переносимый bidi/tab layout заметок TIF/PDF

Обязательное дополнение [аннотаций](document-annotations-assignment.md),
[PDF authoring](pdf-note-authoring-assignment.md) и [ADR 0009](../adr/0009-annotation-rasterizer.md).
Статус: logic/visual implemented; Unicode/native acceptance below, wider GUI/fidelity pending.

## Legacy и принятое решение до реализации

`ReadWriteDrawExtensions.DrawTiffAnnotationSimpleTextData`, 748–765,
вызывает GDI+ DrawString с rectangle и обычным StringFormat. Явных tab stops,
RTL paragraph flag, Unicode data version или алгоритма shaping в исходнике нет.
Текст/point font, secondary colour, mark rotation и clip должны сохраняться;
фактические GDI+ glyph metrics/tab/bidi на corpus пока не измерены. Новая общая
реализация переносима, используется также для vector PDF AP. DIV-103 фиксирует
детерминированные правила вместо зависимости от GDI+ и установленной Windows.

## Контракт

1. Исходная Unicode строка сохраняется дословно в draft/native metadata. CR/LF
   и Unicode line/paragraph separators делят только layout view на paragraphs.
   Strict UTF-16: malformed surrogate,
   неподдержанные control characters — отказ, без replacement. Tab допустим;
   bidi formatting/isolate controls участвуют в разрешении direction. ZWJ/ZWNJ,
   variation selectors и combining marks остаются у shaper, не удаляются целиком
   вместе с UnicodeCategory.Format.
2. Общий paragraph base level=0 соответствует отсутствию RightToLeft в legacy
   StringFormat; explicit embeddings/isolates разрешаются UAX #9. Resolve весь
   paragraph один раз, сохранить UTF-16 mapping и уровни для line slices; не
   переопределять направление по первому символу каждого префикса Fit.
3. Использовать pinned Apache-2.0 managed bidi core RichTextKit и официальные
   Unicode17 bidi/bracket properties. Импортировать только font/UI-independent
   core/helpers; namespace internal, убрать unused thread-local instance и overload
   BidiData. Оригинальные copyright/license headers и provenance сохранить.
   Полный RichTextKit package не нужен: он дублирует существующий Skia/font/layout
   engine и связывает его версию; ICU native добавил бы новый OS/ABI deployment.
   Скорость и Unicode conformance не объявлять без последующих измерений.
4. Линии остаются grapheme-safe, существующие newline/whitespace wrapping и
   exponential/binary fitting. Использовать paragraph-resolved levels, line L1
   trailing whitespace reset, level/script runs и L2 visual run order. Script
   берётся из pinned HarfBuzz UnicodeFunctions, Common/Inherited привязываются к
   соседним runs; не угадывать Hebrew/Arabic по диапазонам. Direction передаётся
   HarfBuzz buffer явно, glyph mirroring/shaping выполняет backend.
5. Tab — отдельный advance к следующему stop, интервал равен измеренной ширине
   восьми пробелов выбранного font от начала строки, не сохранённые вставленные
   пробелы. Считать advance при Fit и Draw одинаково; no tab glyph/notdef substitution.
   Локальный Unicode glyph/control view не меняет исходный текст. Подчёркивание/
   strikeout, clip/font gate/physical DPI и rotation продолжают прежний контракт.
6. Bidi instance и buffers принадлежат одному paragraph/layout operation, не
   глобальному cache. Общий WorkBudget учитывает resolution/shaping characters,
   token проверяется на границах paragraph/run/fit; native parent deadline/job
   ограничивает calls без cooperative cancellation. Property tables immutable,
   bounded embedded resources, без runtime network/reload/OS locale inference.
   Glyph0/missing family, invalid positions и запрещённое PDF font embedding
   остаются отказом, без скрытого fallback. UI/API layers не зависят от bidi core.

## Приёмка после logic/visual

Official BidiTest/BidiCharacterTest для pinned data; Latin/Cyrillic/Hebrew/Arabic,
numbers/neutrals/brackets/isolates/embeddings, combining/supplementary/ZWJ, line
breaks и paragraphs. Tabs на начале/после text/wrap/RTL/rotation/non-square DPI.
TIF preview/Burn и PDF vector AP/native reopen/independent reader используют один
layout. Проверить original text byte-for-byte, font/embedding errors, work budget,
cancellation/worker kill, память и время на 64K text/many narrow marks; finite GUI.
Сборка не является conformance, glyph/pixel parity или доказательством performance.

Logic slice implemented 04.10.2026: immutable embedded property table, paragraph
scalar/grapheme mapping, managed level resolution, contextual script runs,
line trailing reset/reorder, explicit buffer direction and shared tab measurement.
Directional controls are removed only from the detached glyph view; original
metadata and ZWJ/ZWNJ remain intact. One native buffer per run is disposed before
return; Fit discards individual results without a combined glyph-array copy.
Focused format/verify, Release build (0 warnings/errors), 33 existing imaging/
process/architecture regressions PASS (25 s), plan consistency 42 scenarios/21
areas. New Unicode/native/typography/performance/GUI acceptance remains pending;
these existing regressions do not cover the new layout.

Первичные источники:
[bidi core](https://github.com/toptensoftware/RichTextKit/blob/e28a3f583a0d9b2221baab25b730f3bc5a863d35/Topten.RichTextKit/BidiAlgorithm/Bidi.cs),
[UAX9](https://www.unicode.org/reports/tr9/),
[Unicode17 properties](https://www.unicode.org/Public/17.0.0/ucd/extracted/DerivedBidiClass.txt),
[brackets](https://www.unicode.org/Public/17.0.0/ucd/BidiBrackets.txt),
[pinned SKShaper](https://github.com/mono/SkiaSharp/blob/v4.153.1/source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/SKShaper.cs).

## Acceptance 04.10.2026

`AnnotationBidiConformanceTests` passes the complete pinned Unicode17 corpus:
770241 BidiTest mode cases and 91707 BidiCharacterTest cases; no differences in
resolved levels, paragraph direction or scalar L2 ordering. Original files are
losslessly compressed test-only resources with SHA-256 verification and Unicode
license; no runtime/download/build check was added. Measured corpus work ~2–3 s.
`AnnotationBidiParagraphTests` adds 11 line-adapter checks for mixed numbers/Hebrew,
line-end whitespace, isolates, combining/supplementary/ZWJ graphemes, separate tabs,
strict UTF-16/control rejection, cancellation, shared budget and the 64000-character
limit (~118 ms resolution on this VM). Invalid surrogate fixtures are constructed
from numeric code units: CLR attribute string serialization would replace them.

`AnnotationTextRasterTests` adds 11 native checks: monospaced tab/reference pixels
at all four orientations and 150x300 DPI, paragraph separator equivalence with
Cyrillic/Hebrew/Arabic, missing-font/glyph failure/recovery, PDF vector glyphs without
base images, and a clipped 60000-character narrow note (~15 ms, 1 MiB frame).
This is a sampled measurement, not cold/font-cache throughput or GDI pixel parity.
The full native-worker PDF authoring/reopen test now also retains mixed RTL/Arabic
and tab text exactly. 25 selected tests passed (24 new plus that updated case).
Font embedding restrictions beyond unavailable family, broader scripts/font corpus,
independent rendered PDF pixels and typography-specific GUI remain open.