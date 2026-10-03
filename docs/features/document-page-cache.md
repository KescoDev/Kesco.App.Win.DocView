# Кэш полных страниц: внутренний конфиг и повторный просмотр

Решение пользователя 03.10.2026: приоритет отзывчивости, надёжный ограниченный
кэш разрешён по умолчанию; возможность отключить — **только внутренний конфиг**,
без переключателя в интерфейсе. Это отменяет промежуточное предложение выключить
кэш по умолчанию. Кэш thumbnails и текущий displayed frame — отдельные владельцы.

Реализовано: `DocumentView.FullPageCacheEnabled` в appsettings.json,
optional `DOCVIEW_FULL_PAGE_CACHE_ENABLED` override и основной exe
`--full-page-cache true|false` (также equals-form); CLI имеет наивысший приоритет.
Default true; malformed flag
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

B12 private working-copy renderer также должен соблюдать флаг и exact graph/page
identity; mutation/access freeze инвалидируют pixels. Этот source immutable lease
имеет отдельный read-share guard, но сохранение остаётся B13. До подключения B12
cache/viewport не объявлять этот draft path cache-verified.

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
default JSON true — 2 подтверждённых hits; process override false — 0 hits.
Real SQL/native PDF + TIFF 116737622 bytes / 200 pages, 9 realized thumbnail
containers, source hashes unchanged, actual app/worker exit. Checkpoints visual
просмотрены; UI не получил config toggle. Скриншоты/result/logs только TEMP:
`docview-native-content-ui-aa11d8cbde4d4d0d90cc1a31b79817e6` (enabled),
`docview-native-content-ui-90f3251c33c64e8daf847ae7f2d52f71` (disabled).
Это локальная stand acceptance, не production parity или cold-disk benchmark.
B12 draft cache/render GUI pending.
