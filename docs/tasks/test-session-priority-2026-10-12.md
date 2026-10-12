> Дополнение 12.10.2026 10:42 МСК: [INC48-6…9](test-session-followup-2026-10-12.md) добавляет А PDF save, фокус поиска, иконки дерева и компактную навигацию. Уточнённый порядок А указан там; scope Б неизменен.

# INCIDENT-48 — приоритет реальных отказов тестового запуска

Уточнение по пользовательскому сообщению 12.10.2026 10:21 МСК. [Разбор лога](../audits/test-session-2026-10-12/triage.md).
Текущие ветки revision47 сохраняются. Новые блокеры выполняются **до** оставшейся archive replacement/общей fidelity matrix. Не бросать уже сделанные локальные изменения: checkpoint и безопасное продолжение без reset/clean. После scoped исправлений вернуться к revision47, не запускать чужие работы. Факсы paused; B45-CLOSE-122 всё ещё отложен.

## Агент А — UI crash, затем electronic forms

Ветка codex/agent-a-archive-replacement-2026-10-12.
1. Получить exact deployed build/available app trace; воспроизвести INC48-1 в actual WPF с UI Automation client, checkbox read-state updates, virtualization/recycling, folder/catalog refresh, selection и быстрыми transitions. Стек указывает на null item при построении DataGrid peer; сначала установить таблицу/источник null/transient state. Исправить слой, нарушающий WPF contract. Недопустимо просто отключить UIA, удалять все peers, сделать fatal exceptions всегда Handled или продолжать с повреждённым state.
2. Regression должен вызывать прежний failure/проблемный lifecycle и подтверждать работающий список, read marks, выбор/клавиатуру/accessibility после обновлений и штатное закрытие. Обычный smoke без UIA недостаточен. Не возобновлять close122 и не считать этот failure его причиной.
3. INC48-5: пройти legacy ShowHTMLDoc/выбор electronic variant → чтение ТипыДокументов.URL → параметры id/docview/NoSign → выбранный browser engine → actual navigation/auth/cookies. Сначала проверить почему Content.ElectronicForm не вызывается; не ставить URL из головы.
4. Пользователь ожидает открытие по существующему DB URL. Отдельный обязательный env allowlist сейчас может блокировать его ещё до SQL. Подготовить и записать source-based решение DIV для устранения этой лишней зависимости в штатном document-scoped пути: actual authorized document/type URL, корректные http/https и точные origins, нужные legacy redirects/auth/engine. Не отключать browser boundaries глобально, не wildcard-enable всё, не ослаблять TLS, не переносить доверие из DB URL на произвольные callbacks/launch/employee selectors. Если исходный endpoint требует IE compatibility, использовать существующий совместимый host; Chromium default не доказательство совместимости.
5. Проверить URL present/absent/malformed, document with/without images/electronic data, Work/Found/Catalog/child, смену selection/прав, cancellation/close, late callbacks и actual navigation. Чтение форм и HTML print — разные задачи. Отсутствие доступа к рабочему endpoint обозначить отдельным gate, доступные client defects исправить.
6. Добавить минимальную наблюдаемость конкретных pre-navigation отказов/выбранного engine/источника URL (без raw в Git/protected files; existing raw console policy сохраняется), не новый logging pipeline.

А дополнительно владеет нужными MainWindow/DataGrid/Core workspace и ElectronicForms/Application/Infrastructure/Sql content form-reader/browser configuration/UI composition files. Общий Program/config/solution и канонический DIV только А. tests/DocView.Tests — его UI/form tests, новые proof roots tools/validation/test-session-ui-48. Нужные изменения persistence Content reader согласовать exact scope с Б: Б этот reader не меняет. Protected host остаётся запрещённым.
Отчёт docs/audits/agent-a-test-session-2026-10-12/report.md/json с evidence actual failing→fixed и separate form policy/native endpoint status.

## Агент Б — реальные annotation/stamp/integrity случаи

Ветка codex/agent-b-image-fidelity-2026-10-12.
1. До дальнейшего расширения synthetic matrix взять readonly источники cases из triage при наличии доступа. Не создавать замены этих IDs, grants/schema и не менять archive bytes. Записать исходные file hash/format/tags и actual worker refusal. Если файл недоступен, сначала улучшить reason/test cases по доказанному контракту; requested fixture gate отдельно.
2. INC48-2: pinpoint Wang envelope/record/mark/font/encoding/DIB/tag feature или иной worker UnsupportedContent. Сопоставить legacy; воспроизвести на минимальном безопасном fixture, исправить допустимую поддержку и покрыть actual render/reopen на Native и Managed. Нельзя удалить annotations/игнорировать unknown records/безусловно переключить на Managed ради видимого изображения. Unsupported действительно незнакомого формата должен называться конкретно; не писать «всё реализовано» по generic test.
3. INC48-3: восстановить первичный typed failure/inner chain в Stamp.ComposePage и определить точное validation место; сравнить фактические SQL stamp/signature projections и legacy semantics. Read-only existing stamps не равны create/edit rights. Не отключать signature/rights checks и не скрывать DB overlays. Исправить только доказанный mapper/compositor/geometry/validation defect; regression с несинтетически упрощёнными фактическими свойствами.
4. INC48-4: показать expected vs actual format/pages/bytes/source identity и этап IntegrityViolation. Отличить данные/архивную копию от parser/check defect. Не объявлять файл повреждённым без независимого чтения. Existing originals и БД неизменны.
5. После исправлений вернуться к fidelity47 matrix, добавив эти classes как обязательные regressions; прежний bitmap-only Wang PASS не закрывает их. Не ждать А и не менять его save/UI/form code.

Для INCIDENT48 Б получает узкое дополнительное **product ownership**: src/DocView.Imaging/ (Wang/TIFF/annotation/stamp raster paths по доказанным findings), src/DocView.Imaging.Worker/ соответствующие read/render paths, соответствующие src/DocView.Imaging.Contracts, src/DocView.Infrastructure/Content/ProcessPageRenderer.cs, src/DocView.Application/Signatures/DocumentStampOverlayService*.cs, src/DocView.Persistence.SqlServer/Signatures/SqlDocumentStampOverlayReader.cs и непосредственный DocumentStampPageComposer при необходимости. Это override прежнего blanket src read-only только для этих дефектов. Не менять archive save/output protocol/UI/Program/build defaults/SQL form reader.
Новые regression tests держать в собственном tests/DocView.ImageQuality.Validation или новом отдельном tests/DocView.Incident48.Imaging.Tests, свои scripts tools/validation/image-fidelity-47. Общие tests project/solution files А не трогать; existing tests/DocView.Tests читать/запускать без правок. Если нужны дополнительные files или общий contract вне scope — точный handoff координатору до edit, продолжить независимые части.
Отчёт docs/audits/agent-b-test-session-2026-10-12/report.md/json плюс обновлённые fidelity findings. Raw evidence вне Git.

## Стыки, публикация и приёмка

А не меняет imaging/stamp roots Б; Б не меняет UI/forms/save roots А. Если replacement А требует imaging writer fix — отдельный handoff, не пересечение. Contracts для Б только read/render, для А save; не редактировать один physical file параллельно. AGENTS/START/tasks/common ownership остаются координатору.
Source available on GitHub не доказывает, что это deployed build пользователя. Exact pins обязательны для claims. При отсутствии Windows/corpus/endpoint не выдумывать runtime PASS. No production send/save/replace в рамках incident reproduction. Только scoped permitted test fixtures/controlled ports.
Обычные commits/push своей ветки, существующий work сохранять; merge в integration не выполнять. Финальное принятие отдельно; пользовательская проблема не закрывается только unit tests. Все исходные failures, own cleanup receipts и ограничения сохранить.

## Обязательный повтор пользовательского маршрута

После focused regressions А выполняет конечный actual GUI прогон не менее 10 минут по архиву: смена папок/документов, отметки прочтения, открытие электронной формы и обычное закрытие; по возможности с тем же UI Automation клиентом. Это smoke устойчивости после падения на четвёртой минуте, не доказательство отсутствия всех races. Б повторяет все доступные перечисленные image cases с аннотациями/штампами и сохраняет отдельный outcome каждого. Если для совместного прогона нужны fixes обеих веток, передать координатору exact SHAs; самостоятельно объединять ветки нельзя.
