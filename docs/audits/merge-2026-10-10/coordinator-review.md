# Merge 10.10.2026 — source integration; Windows validation pending

Статус **MERGED_SOURCE / RUNTIME_PENDING**. Пользователь подтвердил порядок merge -> узкая проверка А -> новые функциональные ветки после PASS. Координатор Windows/.NET/WPF не запускал.

## Источники и сохранность

| Источник | Commit |
| --- | --- |
| Прежняя integration | 410b6e241a2a73076e0e2eb3d80287f08039d137 |
| Итоговый А | dbc8facd488751cb6fe89e33a83f72b9de535f17 |
| Итоговый Б | 504e35363f75c12ce795ec46d19db3c4b3dba624 |
| Product merge | bd56399b5ae19471bdf5305dbc56835c324471af |
| Product tree | 1330ba39e53aeb03f045665851c1f13ae5ec00ed |

Обе ветки ahead от одной integration, без behind. Merge имеет всех трёх родителей; история не переписана. Дельты: А100файлов, Б104файла; пересечений0. Tree построен из точных файлов родителей, все2570 leaf entries сверены по path/mode/blob. Новых coordinator product edits или разрешений текстовых конфликтов нет.

Protected src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs сохранил blob abf9a00dd0f61be53ee2f8530d805368d6b83e76. Изменений submodule pointers/.gitmodules в дельтах нет, binary/screenshots/bundles не добавлены. Legacy source не изменён. Старые refs сохранены.

## Рассмотренные результаты

А: COMPLETE_AVAILABLE_SCOPE / EXTERNAL_AND_INTEGRATION_GATES_REMAIN; product fb320672637bb44211845433a948ff0989b4e42f. По report:299 focused cases passed, actual startup/preferences/roles/SQL/IPC evidence с раздельными final и earlier relevant-source pins. Один CS4014 deferred-notice warning и platform warnings раскрыты; historical BGA018/019/020 не превращены в FIXED.

Б: SCOPED_HANDOFF_WITH_GATES; product1ebf65f184f31bc1d8ebb5042e13c8bd3b9ff127. По report:181 distinct latest passed,39 actual WPF assertions,15 actual controlled Report2005 worker/import assertions; first failures сохранены. BGA005/007 partial с точным conditional-overwrite gate; native controlled evidence не равно domain acceptance.

После product pins до итоговых branch heads менялись только report/acceptance/proposal docs. Координатор прочитал оба report/JSON и integration handoffs; просмотрел ключевой код startup, SQL role/diagnostics/logger, native mutation/completion boundary и form routes. Это scoped source/report review, не полный аудит204файлов и не собственный Windows test run.

## Подтверждённые ограничения, не ошибки merge

- Shared Menu.Print в А требует SelectedImage; новая Б NativeElectronicFormPrint factory ещё не создана в Program. Native mutation/recovery/copy ports требуют отдельных menu/CanExecute bindings. Merge это не реализует.
- MessageOnEndSign consumer и native fax-recipient editor остаются handoffs.
- ADR0007 прямо требует доказанного conditional overwrite через metadata COMMIT/file replacement, включая legacy writers. Б не снял этот guard; существующий RPC не принимает expected revision. Нужен отдельный contract review, не административный запуск процедуры для объявления PASS.
- HTML/live ReportingServiceURL/домен/обычный оператор/SQL2008R2/устройства/новый RC и native DPI150/200 остаются отдельными gates.
- Общие DIV/progress proposals пока не превращены в финальную полную приёмку.

## Следующий шаг

А **MERGE-ONLY-07** в codex/docview-rewrite: [точное задание](../../tasks/agent-a-merge-only-validation-2026-10-10.md), исключительно ошибки объединения и адресная Windows проверка pinned product. Б **WAIT_MERGE_ONLY_07**. Общая интеграция отсутствующих bindings и пересмотр overwrite-контракта отложены до проверки. Старые agent source refs не синхронизируются с продуктом автоматически: туда публикуются только уведомления о переходе/ожидании.
