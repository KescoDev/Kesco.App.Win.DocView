# A-DEV-04 — закончить связанные desktop-сценарии редактирования и сохранения изображений

Ветка `codex/agent-a-development`. База: принятый development checkpoint `5e262653d370c693ed9058e07718f8f022eedff9`; [review](../audits/agent-a-workspace-review-2026-10-06.md).
**Один крупный этап**: реализовать все независимые поддерживаемые части, затем один итоговый handoff. Не останавливаться после отдельного диалога или исправления.

## Пользовательский результат

В существующем standalone `--demo-save` / `--demo-save-unc` пользователь выбирает реально существующий stand-документ/изображение, открывает редактор, сохраняет весь изменённый результат в поддерживаемом режиме, видит актуальный результат и может удалить разрешённое изображение. Отмена сохраняет черновик; неопределённый результат остаётся доступен для точного восстановления и блокирует опасные новые операции. Это продолжение существующего B13, не новый механизм сохранения.

## До реализации

Прочитать актуальные document-save-progress, document-save-desktop-assignment, document-save-editing-preparation, document-save-catalog-owner-assignment, document-archive-mutations-assignment, A-DEV-01/C1 и A-DEV-02 handoff; legacy exact sources для SaveAll/ChangeFile/удаления. Уточнить один `docs/features/agent-a-image-workflow-assignment.md`: доступные stand capabilities, точные источники/назначения, владельцы и границы эффектов. Исторические native gaps не объявлять готовыми по simulator.
Использовать существующие coordinator, journal, runtime, editing registry/reservations, catalog и deletion service. Не создавать второй engine, журнал или provider. Сначала подтвердить конкретный existing stand replacement contract; native full-original/master gate не обходить.

## Связная реализация

1. Закончить выбор назначения внутри доверенного stand-каталога: действительные подтверждённые документы/изображения, свежий captured target/revision/rights. Не принимать произвольный положительный ID за authority. Список/выбор ленивые и ограниченные; новый selector относится к А и не использует правку форм Б.
2. Подключить **SaveAll из живого shared editing capture**, а не только local import: тот же queue-owned снимок и однократная передача output. Довести обычное полное stand-замещение изображения там, где существующий adapter действительно поддерживает нужный контракт; иначе честное unavailable для этого режима, с конкретным отсутствующим контрактом, и продолжение остальных пунктов. Существующие new/rendition/printed/subset варианты не регрессируют.
3. Связать review, captured destination и конфликт/dirty-owner decision. Stale revision, подпись, отзыв прав, занятый editor, Cancel и повторное нажатие не допускают второй dispatch/неявный discard. Законченный save обновляет реальные committed catalog facts/preview; simulator receipt не checkpoint-ит native draft.
4. Закончить **desktop удаления разрешённого stand-изображения** через существующие DocumentImageDeletionViewModel/service/boundary. Точный текущий выбор, явное подтверждение, main/last-content/signature/history guards и shared editor reservation. Удалять только предусмотренную current metadata-ссылку; canonical/history bytes и прежние доказательства сохранения остаются. Native document/merge/delete RPC и физическое удаление архивных файлов запрещены.
5. Единый пользовательский цикл unknown/partial → exact readonly recovery → разрешённое explicit completion/reconciliation → обновлённый список. Ни save, ни delete не вытесняют единственный unresolved handle другой операции; неизменный C1 admission распространяется на новые команды. Close/X/Escape, отказ dirty close, failed cleanup и повторное открытие сохраняют ownership. Никакого автоматического повторения эффектов.
6. Закончить source-shaped новые окна/состояния и компактную документацию. Где полноценная capability отсутствует, записать exact blocker и продолжить остальные доступные сценарии; не тратить весь этап на закрытый native gate. Весь B13 остаётся InProgress до отдельной приёмки его оставшихся gates.

## Границы

А: DocumentSave stand Views/desktop partials, portable DocumentSave/DocumentEditor состояния, необходимые existing Application DocumentSave/DocumentArchiveMutations/DocumentEditingSession и Infrastructure stand реализации, связанные meaningful tests и новый `tools/validation/image-workflow/`.
Не менять Persistence/DataAccess, SQL/server-visible patterns, schema/column checks, master/native capabilities, B14/output roots, browser, external URLs, full-page-cache default или production composition ради этапа.

**49 Views Б по revision4 whitelist не менять.** Главное окно, Content/DocumentContentSurface, MessagePane, DocumentSignaturesPane переданы Б только для визуала. Не менять их модели/публичные команды и frozen support paths, влияющие на этот batch. Общие helpers/resources/CommandIcons frozen. Не подключать новые stand save/delete команды к MainWindow в этом этапе: standalone root обеспечивает законченный результат без пересечения с Б. Editor internals допустимы при сохранении переданного content contract; недостающий exact shared contract — запрос координатору, продолжить независимую часть.

BUI-M01 (карточки автора/редактора и формат дат), S04/F06/cold read остаются открытым backlog; здесь не менять metadata Views или shell ради их закрытия.

## Соразмерная проверка

Сначала вся логика/UI, в процессе сборка и целевые проверки. Meaningful regressions на captured selection/revision, dirty reservation, unknown interleaving save/delete и восстановление. Комбинации прав/main/last-content/stale проверять в portable/contract/actual-worker tests без GUI-дублирования всех комбинаций.
Один связный supervised GUI набор: trusted target → edit → supported save → reopen; Cancel/dirty retention; image deletion allowed/refused; lost response/recovery. Local и marked UNC подтвердить по реальным IO-различиям, не повторять все старые 14/16 сценариев. Сохранить source/canonical hashes, историю и actual owned exits.
Один итоговый full unfiltered SQL/save opt-in suite после всего этапа обоснован общим save/recovery admission. После узкого исправления — затронутые проверки; полный повтор только по конкретному широкому риску. Docs-only не требуют runtime.
Staging/desktop/SQL fixture использовать последовательно с Б, finite supervisors и cleanup только своих процессов. Первый failure сохранять, не retry до случайного PASS.

## Публикация

`docs/audits/agent-a-image-workflow-handoff.md`: exact implementation/tested/report SHAs, завершённые сценарии и unavailable modes, результаты и ограничения, сохранность источников/receipts/черновиков, release стенда. Обновить save progress и ready-forms; новые формы не передавать Б самостоятельно. Обычный commit/push своей ветки, проверить remote HEAD, затем ожидать review. Coordinator files не менять.
