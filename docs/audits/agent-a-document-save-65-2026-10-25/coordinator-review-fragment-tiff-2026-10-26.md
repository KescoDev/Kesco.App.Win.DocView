# Координатор: А65 — SaveFragment и первые TIFF compatibility изменения

26.10.2026. Проверенный HEAD `f21f33392bd96bd50a62784a830db117d6882422`, диапазон после `58b60cbfc4ae8349c7cba25c45cad0c29b7baaa5`. Product: `d9dace1a` (dialog lifetime), `3f14b089` (DPI), `66dc23e1` (YCbCr q0 metadata).

Проверены все product patches этого диапазона, targeted test sources/projects, актуальный report и ключевые receipts. Это статическое review и проверка опубликованных свидетельств; Windows build/GUI/SQL координатор самостоятельно не запускал. Protected host не читался, в diff отсутствует. Новых конкретных блокирующих регрессий в просмотренных изменениях не установлено.

## Решение по предыдущим замечаниям

- **C65-05 закрыт в проверенном scope.** SaveFragment больше не имеет общего двухминутного deadline. Аналогичные explicit finiteAction:false назначены подтверждённым dialog routes без изменения default остальных Local actions. Owner cancellation/drain и отдельные dependency deadlines остаются.
- Runtime evidence: обычный hybrid GUI SaveFragment ждал144.634с до final submit, затем native op03e1e000 создала doc37325/image446, Completed. Fresh verifier19 подтвердил crop457×229, реальные bytes/pixels/DPI, отсутствие missing blocks и SQL0 после admission. Исходник443 и исходный graph сохранились. Work reopen и Menu.Exit0 подтверждены receipt.
- Отдельный Cancel-v3 не отправлял запись и сохранил source/draft; Groups dialog151.726с→Cancel подтверждает дополнительный dialog route. Это не15 отдельных GUI-прогонов и не полная visual parity.
- **C65-02: принять первые реализации в узком scope, оставить общий пункт OPEN.** C65-03 (исторический PDF-инцидент) остаётся OPEN. C65-01/C65-04 сохраняют принятие прошлого review.

## Что изменилось по TIFF

### DPI

Единый TiffDensity.Read используется при source inspection, sample admission и output reopen. Отсутствующий/нулевой DPI трактуется как unknown; отрицательное/нечисловое/бесконечное значение, доступное из codec, не принимается. Исходные tags не заменяются выдуманными72/96/300 DPI.

Authored gray/RGB/valid palette matrix, q0 subset/q90/whole-copy и existing palette cases: один70-case набор PASS на Native и Managed. Negative supplied facts не доказывают обработку всех malformed on-disk rationals; отчёт эту границу признаёт. Четыре реальные zero-DPI пути одновременно имеют missing ColorMap и один общий SHA: это не четыре разных исправленных изображения. После правки они по-прежнему безопасно отказаны по palette.

### YCbCr

Typed validation529…532 и q0 subset без изменения samples добавлены в существующий writer. Принимается узкий профиль: photo6, unsigned8×3, planar1, orientation1, compression1/7, explicit530/532, bounded rational/shape checks. Для compression1 проверяются integral sample grouping и exact declared chunk bytes; range/palette guards не убраны. Optional529/531 сохраняют отсутствие вместо записи новых default tags.

22-case набор на каждом backend, authored1×1/2×2 и actual00011555.TIF подтверждают scoped успех. Прямой current API создал из двухстраничного00011555 одно выбранное изображение793×1123/102446bytes с exact compressed chunks/color/JPEG metadata и согласованными source/output pixel oracle. Отдельные BGRA/RGBA hashes сравниваются каждый внутри собственного представления.

00011556 q0 — opaque whole-file copy, не второе доказательство subset. Десять успешно завершённых diagnostics включают ожидаемые отказы; их нельзя назвать десятью успешными преобразованиями.

q90/crop YCbCr по-прежнему Unsupported; orientation route не включён. Нет общей поддержки missing530, gray-JPEG normalization, damaged-data recovery или гарантии arbitrary JPEG-stream completeness. Исходный corpus23/61/1 не пересчитан этим checkpoint.

### Полнота исходного raster

Добавлены actual Page/Thumbnail наблюдения девяти выбранных TIFF; у00006328 оба кадра HasMissingRasterBlocks=true. Это полезно отделяет показ восстановленного кадра от полноценного исходника. False у остальных кадров не доказывает целостность каждого raster block всего документа.

## Что нужно сделать дальше в текущем TIFF направлении

1. **Закрыть интеграционное доказательство новых capabilities.** GUI SaveFragment использовал отдельную frozen composition до новых imaging changes; итоговая Native сборка66dc23e1 успешна, но новых TIFF archive writes ею не было. Для00011555 q0 subset и валидного zero-DPI authored файла пройти штатный worker/preparation→разрешённый native save→fresh ordinary reopen. Проверить формат/pages/pixels/chunks/metadata, источник, SQL0 и clean shutdown. Не переигрывать Completed операции; использовать собственный новый fixture. Это целевой тест двух возможностей, не повтор всего corpus.
2. Продолжить ранее согласованный TIFF plan: YCbCr rotation/flip с доказанной совместимостью raw/normalized geometry и потребителей; затем узкая gray-JPEG compatibility. Orientation shortcut включать только при выполнении interoperability/layers gates прошлого review. Crop/цветовые преобразования не имитировать metadata-only поворотом. Неполные strips/отсутствующую palette не исправлять незаметным белым заполнением/выдумыванием цветов.
3. **Сделать новые regression tests регулярно запускаемыми.** Сейчас DensityTests/MetadataTests находятся в отдельных tools/validation projects; обычный tests/DocView.Tests.csproj эти классы не включает. Кроме того ActualPinnedJpegSubsetRetainsCompressedBytesAndIndependentConsumerPixels безусловно требует C:\Dev\corpus\Files\00011555.TIF. Синтетические self-contained regressions включить в основной адресный test workflow либо явный общий validation runner; corpus-bound test вынести в отдельно запускаемый интеграционный набор с документированной fixture. Не коммитить закрытый файл и не заменять отсутствие файла тихим PASS. Это воспроизводимость/поддержка проверок, не установленный product defect.
4. Публиковать before/after по конкретным операциям/профилям; различать unchanged whole copy, q0 subset и transform. Не требовать закрытый исходный PDF для продолжения независимых TIFF исправлений.

Сборки: опубликованный final Native WPF/worker/browser build0errors; existing warnings/dependency advisories не исправлялись этим диапазоном. Полный повтор GUI на final combined build и весь corpus координатор не требует без новой причины; достаточно адресного evidence пункта1 и новых поддержанных операций.

А65 остаётся ACTIVE из-за незаконченного C65-02; C65-05 не перепроверять по кругу. А66 пока приостановлен. Изменения уже в codex/docview-rewrite, отдельный merge не нужен. Постоянные Native/cacheOFF/RAM/SQL0+120, protected/paused факсы и запреты production writes/публикации сохраняются.
