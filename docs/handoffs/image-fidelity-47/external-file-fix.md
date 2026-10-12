# Дополнительное поручение пользователя: внешний файл в главном редакторе

Статус: **PASS_SCOPED — открытие внешних файлов и отключение общих папок в дереве**. Это не закрытие всего INCIDENT-48/fidelity47.

Product: `a05c6e77e95ddcbc16e5388ba3a15d7616c1b08d`, tree `7149db739b6247582608ac3c6538caaade016f29`. Основание — прямое поручение пользователя после аудита: «исправляй и отключи дополнительно отображение общих папок в дереве». Узкое пересечение с MainWindow/workspace разрешено этим поручением; остальные назначения А не импортированы. Перед commit принят только coordinator docs commit `c9130e2e53efc0cdee1cdc7154c87fdbfa83df13` fast-forward, product в нём не менялся.

## Итог поведения

OpenFileLaunch и «Документ → Открыть файл…» открывают выбранный файл в основном окне через существующую полную DocumentEditorSurface, вместо отдельного IncomingFilesWindow с одностраничным preview. В дереве появляется каталог с полным путём и выбранный файл; полный путь также показан над редактором и в строке списка. TIFF/PDF многостраничные, JPEG/PNG/BMP одностраничные. Используются существующие страницы, миниатюры, масштаб, поворот, undo/redo и команды подготовки редактора. PageUp/PageDown, Ctrl+B/N и Ctrl+Z/Y работают с файловым редактором; F5 проверяет актуальность источника.

Отдельный LocalDocumentEditingOwner использует существующую очередь/граф/рабочие leases/worker, с реальным файловым source authority. Нет вымышленных Work/archive/fax IDs и SQL-импорта при открытии. Архивные editor views по-прежнему делегируют свои решения исходному protected host через адаптер. Cache для локального owner OFF. Ошибка missing/sharing при подготовке не заменяет текущий редактор. Изменение источника блокирует правки и публикацию прежнего кадра; исходные байты не перезаписываются. Проверяется длина и creation/write timestamp открытого файла; это не криптографическая идентификация неизменности внешнего файла при сознательном восстановлении всех этих метаданных.

Cancel сохраняет текущий редактор и черновик; Discard закрывает только подтверждённую ревизию. Поздняя правка между вопросом и закрытием не теряется. Подготовленный новый owner/visual освобождается при отказе. Закрытие MainWindow отменяет и наблюдает свой незавершённый import прежде, чем освобождать runtime. Ошибки открытия и revalidation проходят через общий logger с OperationId, путём, типом и HResult, без второго логгера.

Shared.Roots полностью исключены из projection дерева; собственные Work roots сохранены. Shared service/права/процедуры не удалялись.

## Точная область изменений

- Application: source authority и минимальное расширение проверки/лог-scope DocumentEditingSession; новый LocalDocumentEditingOwner.
- Presentation.Core: новый editor-view lifetime adapter, дополнительный constructor DocumentEditorViewModel; файловые узлы/контекст ArchiveWorkspaceViewModel, исключение Shared.Roots.
- WPF: новые DocumentEditingRuntime.LocalFiles.cs и MainWindow.ExternalFiles.cs; узкие вызовы в MainWindow.cs/LegacyLaunch.cs/Layout.cs/Features.cs.
- Собственные regression tests и ExternalFileProof; общий AGENTS/state/CSV/ownership не редактировались.

Protected `DocumentEditingHostService.cs` по-прежнему blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Пользовательский `experiments/` сохранён. Main/integration/чужие refs/submodules/tags, SQL schema/права и реальные архивные файлы не изменены.

## Проверки

Обе Release сборки WPF/proof завершились без ошибок. Последние incremental proof builds — 0 warnings; при пересборке зависимостей остаются прежние XML/management предупреждения.

Focused portable regressions: **88 PASS, 0 FAIL, 9 SKIP**, total 97. Включены LocalFileEditingTests, ExternalFileWorkspaceTests, DocumentEditorViewModelTests, DocumentEditingSessionTests, DocumentEditingHostTests, WorkspaceListTests, SharedFolderTests и DocumentSaveStandRuntimeTests. Девять исходных opt-in stand tests последнего класса требуют отдельно подготовленного standalone archive/worker; их не выдаём за выполненные. Семь новых проверок файлового контекста/owner выполнены, без пропусков.

Actual MainWindow + actual worker: **Managed 24/24 PASS, Native 24/24 PASS**. Оба прогона проверяют кириллицу/пробелы, CLI consumer, видимый путь/выбранный узел, реальный BitmapSource в полной поверхности, разные пиксели первой/последней TIFF-страницы, PDF и PNG/JPEG/BMP, rotate/undo, Cancel/Discard, missing/sharing refusal, дубликат пути, возврат в архив/повторное открытие, изменение источника и close во время подготовки. SQL/catalog metadata synthetic, SQL effects=0; реальная архивная/доменная приёмка этим не заявляется.

Evidence локально:

| Receipt | SHA256 |
|---|---|
| `C:\docView_migration\artifacts\AgentB-Incident48\external-managed-complete\external-file-proof.json` | `2C7C25235FFD613837EB926C56E4A510CFD0E1D7C46E23988E2C6FA5DDFD974D` |
| `C:\docView_migration\artifacts\AgentB-Incident48\external-native-complete\external-file-proof.json` | `58B73DD2CED8538EB90DC56C7497B8D79683CA0E06EF2611A22A70CD12B05EFC` |
| `C:\docView_migration\artifacts\AgentB-Incident48\external-tests.txt` | `D4C921BAA30474FEC24C4DE7AC9515D6C003FF2DE74891069765403B21F4B8E1` |

Receipts фиксируют SHA WPF и worker assemblies, PID/start/session. Финальные host PID Managed `19904`, Native `14796`, session 3 завершены; процессов host/worker из собственного ExternalFileProof/bin больше нет. **STAND_RELEASED**, только собственные процессы/ресурсы. У других агентов ничего не завершалось.

Воспроизведение: [ExternalFileProof README](../../../tools/validation/image-fidelity-47/ExternalFileProof/README.md). На failure proof возвращает ненулевой exit и закрывает своё окно через собственный dirty review; запускать с конечным supervisor.

## Границы и handoff координатору

Это открытие файла и подключение существующего редактора. Полный обход содержимого каталога не добавлен: список/дерево содержат явно открытые файлы, до 32 сохранённых навигационных идентичностей, один активный editor owner. SystemFolder/Scan/Fax workflows не переделаны. Файловый dirty prompt имеет Cancel/Discard; Save не включён без реального consumer сохранения этого draft. Native архивное сохранение/новый PDF и post-save composition остаются отдельными путями/назначением А, не подменены сохранением исходного файла или simulator. Координатору учитывать это при последующем объединении UI/save маршрутов; данная scoped приёмка не означает полного legacy parity всех команд внешней папки.

DB-WAIT-CURSOR-01 принят из нового coordinator commit. Новый local-open маршрут DB entry point не добавляет. Существующие borrowed `SqlCatalogStore.AnnotationAuthor.cs`, `SqlDocumentStampCatalogReader`, `SqlDocumentStampOverlayReader` и `SqlDocumentSignatureStore` должны проходить общий DB activity mechanism/desktop adapter А, включая opening/reader/disposal и последовательные DB шаги. Б этот общий executor/UI параллельно не менял; его фактическое cursor coverage здесь не проверялось.

Открытые INC48/fidelity47 findings из прежних отчётов, включая точный stamp transport handoff и полноценные fidelity/output матрицы, этим дополнительным поручением не сняты. Реальные недоступные TIFF/логи не объявлены воспроизведёнными.
