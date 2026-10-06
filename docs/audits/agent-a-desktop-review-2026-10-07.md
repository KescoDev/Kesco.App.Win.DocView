# A-DEV-05 (включая A-DEV-04) — review 07.10.2026

Проверен опубликованный пакет `3f5109fb3c42ecb6d04c7a6fde50ecf653518859` относительно назначения `7457bf38895f9e441550924716be27249967024b`: 14 commits, 61 changed paths, 41 src paths. Итог: **source review выполнен; требуется исправление validation wrapper и доступное evidence. Полная приёмка пакета/визуала не выдана.** Следующий функциональный этап не назначен.

## Что проверено

- Реальный diff: trusted bounded target selection, fresh full revision перед принятием/действием; live SaveAll и exact published source reservation; stand replacement; metadata-only deletion; retained unknown save/delete admission и readonly recovery; monotonic completed deletion proof; shutdown stage verification.
- Workspace: отдельная command band каждого viewer, текущие page commands и ограниченный индексируемый список; верхние variants/signatures; переносимые message tone facts; format-only audit и owned local card без внешнего профиля.
- Новые regression sources и сценарии GUI просмотрены как код. Это не выполнение тестов.
- По compare отсутствуют изменения 31 B-reserved View, LegacyParityVisuals, CommandIcons, Persistence/DataAccess/Domain, проектов и B tools. Product integration не выполнялась.
- Блокирующих дефектов в проверенном продуктовом diff не обнаружено. Это ограниченный source review, не доказательство отсутствия ошибок и не production/native acceptance.

## Происхождение проверок

| Область | Привязка и предел утверждения |
| --- | --- |
| A-DEV-04 | tested/tool `785f8e8ead675c4ea405fda384270decb21c50a2`; reported full 2169/2169, 2143 distinct definitions/result IDs и 26 runtime expansions; четыре connected GUI. Первичные receipts недоступны координатору |
| Передача Б | compare 785f8e8 → 790ca27 подтверждает последующие docs и 9 изменившихся переданных Views; не новый full-tested snapshot |
| A-DEV-05 GUI | product `0537ec5d647fcf2b95b82360d28251522a28ad6b`; compare до `8cfbfd1f6bbaac9e0b7e4b2d4552b4b755ac7c5a` не содержит src изменений |
| A-DEV-05 tests | reported 75/75 и 28/28; финальные 26/26 — повтор новых тестов, не ещё 26 уникальных. GUI Demo/SQL/SqlChild — по отчёту |
| Report | `3f5109fb3c42ecb6d04c7a6fde50ecf653518859` после 8cfbfd1 меняет только документы; требовать runtime rerun из-за этого нельзя |

[Handoff04](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/3f5109fb3c42ecb6d04c7a6fde50ecf653518859/docs/audits/agent-a-image-workflow-handoff.md) и [handoff05](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/3f5109fb3c42ecb6d04c7a6fde50ecf653518859/docs/audits/agent-a-desktop-completion-handoff.md) различают исходники/тесты/отчёт и оставляют ограничения открытыми. Windows/SQL/GUI независимо не запускались. Скриншоты А не просмотрены: опубликованных изображений/доступного evidence manifest нет, ссылки только на private TEMP исполнителя.

## A05-R1 — обход проверки оставшихся процессов после аварии стенда (P2, validation coordination)

В [Test-WorkspaceComposition.ps1](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/3f5109fb3c42ecb6d04c7a6fde50ecf653518859/tools/validation/workspace-composition/Test-WorkspaceComposition.ps1) parent проверяет survivors **только** в catch AbandonedMutexException (строки17–23), но finally всегда ReleaseMutex (строки28–30). Если survivors найдены, текущий запуск откажет, освободит mutex; следующий захват существующего mutex может пройти обычным путём и не проверить survivors. При исчезновении последнего handle новый mutex также не сохраняет сведения об аварии.

Отдельно worker finally (строки255–259) игнорирует результат WaitForExit(5000); общий supervisor также не предоставляет гарантии отсутствия всех descendants после неуспешного cleanup. Parent безусловно освобождает lease. Поэтому нормальный захват mutex сам по себе не доказывает свободный desktop/fixture. Это достижимый дефект guard по исходникам; реальную коллизию агентов координатор не наблюдал.

Исправление в собственном wrapper: preflight после **каждого** захвата до любого GUI/fixture, включая normal/new mutex; консервативный отказ при оставшихся/неидентифицируемых процессах или невозможности доказать свободный стенд. Проверка фактического выхода своих процессов после каждого сценария, до следующего сценария и до отметки release-success. Сохранять первый failure; не убивать чужие процессы, не ослаблять ACL, не менять общий supervisor. Без доказанного выхода не писать «стенд освобождён» и не запускать следующую работу. Возврат mutex при аварийном завершении не должен стирать blocker: обязательный preflight каждого нового запуска обеспечивает отказ независимо от abandoned flag. Б применяет тот же принцип в своём tools scope перед следующим GUI; его текущий пакет не меняется.

## A05-E1 — недоступные материалы review (evidence gap, не доказанный дефект продукта)

Нужны доступные проверяющему безопасные материалы существующих прогонов: source/build/test/tool SHA и hashes, сокращённые извлечения итогов/first failures/actual exits/lease; выбранные synthetic after PNG и сопоставимые before/reference с явно указанными размерами/DPI/состоянием. Не переснимать целые матрицы и не перезапускать full suite ради доставки.

Workspace: main/child toolbar-navigation, верхние variants/signatures, узкие сообщения, audit date/card. Для нового standalone04 достаточно выбранных target/save-current-reopen/deletion-recovery состояний; before новых окон не выдумывать. Legacy reference при отсутствии runtime остаётся SOURCE_REFERENCE_ONLY. Для исторического Б использовать pinned ссылки, не копировать его screenshots в А.

Разрешена явная публикация только проверенных synthetic review материалов в своей A-ветке под docs/audits/agent-a-desktop-evidence/ с manifest; это конкретное разрешение на evidence, не автоматический commit TEMP. Raw SQL/private catalogs, credentials, реальные данные и несокращённые логи не публиковать. Отметить все изображения/embedded bundles review-only и исключить из будущего integration/main tree. Можно предоставить уже существующий доступный authorized artifact вместо Git. Если первичный материал нельзя безопасно предоставить — назвать точный gap; не объявлять просмотренным и не выдумывать receipt.

## Границы результата

W01–W05/M01 имеют source implementation; визуальная приёмка и extreme-name/DPI/runtime legacy не закрыты. Исторические S04/F06/cold transport остаются OPEN; поздний PASS не установил причину. Прежний SQL signatures guardAllowed0 не закрывается без точного evidence реального сценария. B13, native/master/B14/browser/SQL2008R2/full-stage gates не меняются. Full-page-cache default, DIV-052 maximized25/75/manual intent и safety minima сохранены в проверенном diff.

У Б remote остаётся `4ad341e5e4eb07ecdfc803c47059d31c038ba671`, результат B-UI-04 пока не опубликован; локальный прогресс неизвестен. Reservation revision5 сохраняется. [Единый follow-up текущего пакета](../tasks/agent-a-desktop-review-followup.md).
