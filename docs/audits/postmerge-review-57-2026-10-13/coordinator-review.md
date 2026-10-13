# Review57 — изменения после merge и новые задачи
13.10.2026. Пользователь считает merge выполненным; последние изменения Б внесены непосредственно в integration.
Проверенный HEAD **9b1643a2680d313c4e9d768225d5fd3e19abceb1**, tree **13b3f6f04389a64a7066b821619cd9aecfa1da5c**. Это общая product база двух новых веток.
Последний coordinator pin5431406f →21 последующий commit, включая A55/A56 и новые user followups Б. Новые замечания исправляются в отдельных ветках; повторный merge старых refs не нужен.

## Что проверено
Прочитаны A55/A56 reports и source diff, затем post-A56 diff21f4e9f9→9b1643a2, последние два отчёта Б, целевые исходники navigation/cache/source review/scanner/list profiles/controls. Координатор Windows/.NET/GUI не запускал. Review scoped, не полная повторная функциональная приёмка.
- A56: prepared thumbnail sources, bounded batch rotations, отсутствие per-thumbnail access/version/copy SQL, independent thumbnail cache; reported Native actual GUI48 PASS после fit scrollbar feedback fix. Managed163/163, Native163/163 focused tests по отчёту. Historical original dispatcher/domain/foreground gates не переименованы PASS.
- Б78898433: persistent thumbnail worker редактора; operation-local source/signature/stamp reviews сохраняют initial/final проверки. В просмотренных путях снятие повторных reads не подменяет подтверждение записи; полный аудит оставлен Б57. Report167/167 на backend и limited WPF receipts относятся к своему pin.
- Б9b1643a2: explicit scanner input admission вместо SelectedItemChanged replay, legacy header/signature layout, delayed coalesced ROI. Report27/27 на каждом backend и routed WPF scanner/panel checks. Это synthetic providers/routed events, не hardware input/domain/scanner-share availability.
- Source TIFF throughput gains не являются PDF benchmark. Actual measurements documents121/122 после последних исправлений в отчётах отсутствуют.
- Protected host и frozen deadline/activity/cursor совпадают по tree metadata с предыдущими SHA; protected source не читался/не хешировался. Default Managed/full-page cacheOFF сохранены.

## Замечания / назначение
| ID | Наблюдение и evidence | Статус | Исполнитель |
|---|---|---|---|
| R57-01 | ThumbnailLane.SynchronizeCurrentPage при каждом Update устанавливает SelectedItem=preview.PageIndex, если Frame ненулевой. PreviewViewModel.LoadAsync сохраняет старый Frame, PageIndex меняется только по завершении, Status/IsBusy вызывают обновления; GoToPageAsync во время IsBusy молча возвращает. Это конкретный механизм отката выделения/потери следующего ввода. | Source-confirmed race path; actual user keyboard reproduction ещё требуется, editor проверить отдельно | Б57 P1 |
| R57-02 | Пользователь видит повторную/медленную загрузку PDF. В исследованном thumbnail cache нет отдельного PDF запрета, ключи source/page/rotation/geometry и budgets ограничены. Viewer FrameConverter создаёт BitmapSource при повторном binding, offscreen models сбрасываются; это может выглядеть как reload без decode. | User-reported; причина не установлена. Разделить worker decode/cache miss/eviction/model rebind/bitmap allocation | Б57 P1 |
| R57-03 | MainWindow добавляет ExternalNavigationNode Scaner с caption «Сканированные документы», source open создаёт отдельный подключённый root по полному пути; folder loading bounded/lazy. | Source confirmed, новый пользовательский контракт требует «Сканер» как сам root и eager complete subtree | А57 |
| R57-04 | Work grid и external grid создаются отдельно; ExternalListProfile per-context содержит только columns, без sort; LegacyDocumentListProfile распределяет profiles по стилям. | Source confirmed, единый style/profile отсутствует | А57 |
| R57-05 | DocumentContentSurface.Refresh делает toolbar visible по признаку !editing, без самостоятельного условия single document; placeholders живут в preview.Status. | Source confirmed missing unified selection visibility rule; проверить все правые panes и external selection | А57 |
| R57-06 | DocumentContentSurface добавляет только Preview.Rotate; PreviewViewModel имеет clockwise RotateAsync. CommandIcons Preview.Edit и Document.Properties оба toolbar-39.png. EditorSurface уже имеет обе команды вращения. | Source confirmed, восстановить левый поворот именно в viewer и отдельную edit icon без дубликатов editor | А57 |
| R57-07 | После Б часть SQL оптимизирована; Application reader counts в отчёте не равны actual SQL execute counts. | Не повторять сделанную работу и не выдавать её цифры за общий SQL итог; остаточный audit и measured optimizations | Б57 |

Эти замечания не являются основанием отменить признанный пользователем merge или откатить интеграцию. Они включены в задачи57. Полный runtime PASS на текущем HEAD координатор не утверждает; PDF/keyboard и новые UI требования остаются открытыми до исправлений и evidence.
[План/владение](../../tasks/parallel-scanner-pdf-sql-57-2026-10-13.md). Новые commits агентов только в своих новых ветках.
