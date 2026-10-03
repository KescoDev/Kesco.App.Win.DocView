# Кэш полных страниц: внутренний конфиг и повторный просмотр

Последнее решение пользователя 03.10.2026: **для чистоты временно отключить
полноразмерный кэш по умолчанию**, сохранив его реализацию и возможность явного
включения конфигом/CLI. Это заменяет предыдущее default-on решение. Применяется
к обычному просмотру и B12 draft path. В UI переключателя нет. Кэш thumbnails
и текущий displayed frame — отдельные владельцы и этим флагом не отключаются.

Реализовано: `DocumentView.FullPageCacheEnabled` в appsettings.json,
optional `DOCVIEW_FULL_PAGE_CACHE_ENABLED` override и основной exe
`--full-page-cache true|false` (также equals-form); CLI имеет наивысший приоритет.
Default false в appsettings, runtime fallback и Application options; malformed flag
disable + safe warning. Valid explicit process override имеет приоритет над JSON
и его fallback; startup log отдельно записывает effective Enabled, не выводит
это значение из наличия warning. Byte budget 128 MiB, максимум 8 entries на приложение,
lazy page requests only, deterministic LRU. Disabled mode не читает/пополняет
full-page cache; в UI ничего не добавляется. Config читается на старте, без
таймера/reload и без IO в ViewModel. Для изменения требуется перезапуск приложения.

Ключ: captured origin, полная image revision, page index, requested dimensions,
effective stored+view quarter turns. Before every reuse: текущий DB read + archive
scope/location validation, затем isolated worker probe той же копии; after hit —
ещё одна проверка DB revision/rotation/authority перед publication. Worker probe
использует read-only handle, expected size/format и file length/creation/last-write
timestamps. Copy identity остаётся opaque hash, paths не попадают в UI/logs.
Missing/changed copy или unknown evidence = miss, decode заново; malformed transport
or access/timeout не превращаются в successful stale hit. Probe не декодирует весь
TIFF/PDF и не считает 100 MB hash на каждом click. Evidence не является криптографической
проверкой произвольного повреждения файла с восстановленными timestamps; archive
writer обязан обновлять file/DB revision. Кэш не изменяет source/save contract.

Shared session registry владеет cache lifetime. Последний View release инвалидирует
scope/document entries; registry shutdown освобождает все references. In-flight
decode не возвращает удалённую generation обратно в кэш. Pixel buffers immutable
by contract; eviction не забирает текущий frame у View. Native preview не считается
original full-resolution file: cache содержит только bounded requested page frame.

B12 private working-copy renderer соблюдает флаг и exact graph/page/view identity;
mutation/access freeze инвалидируют pixels. Factory-owned draft cache имеет отдельные
полноразмерный и thumbnail budgets; Windows adapter подтверждает текущий immutable
lease с непрерывным read-share guard. При отсутствии такого подтверждения требуется
decode. Сохранение остаётся B13; UI composition/viewport и B12 acceptance ещё pending.
Наличие реализации не означает, что полноразмерный кэш включён или его польза измерена.

B12 DB-штампы не входят в file-only cache. `DocumentContentCatalog` и viewport
миниатюр сохраняют только базовый TIFF/PDF frame; `DocumentStampPageComposer`
после reuse/decode проверяет текущие подписи/геометрию и добавляет слои для видимой
страницы. Составной frame остаётся только у текущего потребителя. Это исключает
повторную выдачу старого штампа из кэша при неизменной image revision. Prefetch
соседних миниатюр не читает/декодирует DB artwork. Изменение поворота между base
render и composition отклоняет результат, включая страницу без штампов.
Полноразмерный cache по умолчанию по-прежнему выключен. Дополнительные DB/native
затраты и новый путь требуют измерения/проверок в общей фазе приёмки B12.

В legacy `Kesco.Lib.Win.DocumentImageEditor/Models/PageModel.cs` поля
`bitmapThumbnail` и `bitmapForView` раздельны и заполняются лениво. `IsSelectedSingle`
при снятии выбора освобождает `bitmapForView`, сохраняя миниатюру; `Dispose` освобождает
оба. Поэтому этот путь legacy не сохраняет несколько полных страниц для возврата
к ним внутри одной модели. На следующем уровне `DocViewImageEditor.imageModelsCache`
удерживает целые `ImageModel`; поэтому он может удерживать и последнюю выбранную
полную страницу разных документов. Это отдельный lifetime, а не общий page LRU.
Текущий displayed frame нужен и при отключённом кэшировании.

После logic/config wiring (UI отсутствует) выполнить cache regression/adapter
tests: enabled hit без повторного decode, disabled repeats, source evidence mismatch,
revocation/revision/rotation/copy changes, size/LRU, cancelled decode и cleanup
generation. Existing B10 preview/process tests + finite existing GUI проверяют
сохранение workflow; metadata-only simulator без physical validator не должен
выдавать фиктивный cache hit.

Проверено 03.10.2026: Release build, 64 PASS / 0 FAIL в focused наборе
`DocumentFullPageCacheTests`, `ProcessRendererTests`, `ImagingTests`,
`DocumentViewerContentTests`. Новые проверки покрывают config, current-source
validation, права/revision/rotation, отдельность thumbnails, LRU/generation и
cancellation. Real worker probe проверен на PDF: та же копия подтверждается,
смена last-write timestamp, archive root и удаление копии отвергают reuse; source
bytes неизменны. Fake contract tests отдельно от real native adapter tests.
Supervised `tools/Test-DocViewNativeContent.ps1` дополнен реальным переходом по
thumbnails 3 → 1 → 3 и проверкой structured cache outcomes. Оба запуска PASS:
тогдашний default JSON true — 2 подтверждённых hits; process override false — 0 hits.
Это историческая проверка до последующего переключения default на false.
Real SQL/native PDF + TIFF 116737622 bytes / 200 pages, 9 realized thumbnail
containers, source hashes unchanged, actual app/worker exit. Checkpoints visual
просмотрены; UI не получил config toggle. Скриншоты/result/logs только TEMP:
`docview-native-content-ui-aa11d8cbde4d4d0d90cc1a31b79817e6` (enabled),
`docview-native-content-ui-90f3251c33c64e8daf847ae7f2d52f71` (disabled).
Это локальная stand acceptance, не production parity или cold-disk benchmark.
B12 draft cache/render GUI pending.

После переключения default на false: focused format/verify, Release build без
warnings/errors и 42 существующих DocumentFullPageCacheTests/StartupLoggingTests/
ArchitectureTests PASS. Это проверяет настройку, прежний cache contract и границы
проектов; новый B12 draft cache, его viewport и GUI ещё не прошли приёмку.
