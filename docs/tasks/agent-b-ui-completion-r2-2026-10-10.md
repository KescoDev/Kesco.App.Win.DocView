# B-UI-COMPLETE-R2 — закончить UI и исправить реальные диалоговые дефекты

**ACTIVE revision37**, только **codex/agent-b-legacy-ui-polish-2026-10-10**, входная база 8183e15d48b0466db40efa33c5904b942c61b576, твой product0dd9fa36. WAIT_MERGE_ONLY_09 отменён. [Общий план](non-fax-completion-r2-plan-2026-10-10.md), [ownership37](non-fax-completion-r2-ownership-2026-10-10.json). Продолжить собственные результаты, не импортировать integration/A product.

Завершить доступный остаток visual package + findings review. H02/H03 больше не остаются «только handoff А»: ты получаешь разрешение на необходимые **узкие поведенческие исправления в своих dialog files**. Остальная business logic остаётся уА.

## Б1 — H03: устранить аварийное закрытие WebSelectionWindow

На текущем exact source воспроизведение уже есть: synchronously completed browser/startup/endpoint disposal → allowClose=true;Close() внутри первого Closing → InvalidOperationException/process exit-532462766.

Применить/улучшить docs/handoffs/legacy-ui-polish-09/web-selection-close-proposal.patch, реализовать и проверить правильный owned close state machine. Одного apply-check недостаточно. Final Close вне активного Closing stack; ровно один disposal/drain, никакой рекурсии, lost exception/unobserved async void, вечного completion или ранней «готовности» до фактического HWND close. Не ослаблять endpoint/session cancellation/allowed origin.

Actual production window с unstarted browser и synchronous ports; delayed startup/browser/endpoint; repeated Cancel/Close; browser failure; dispose error; owner close while pending; cancellation/late callback; точное completion result/error и actual HWND exit. No external web endpoint. Использовать bounded recording/loopback fixture. Сохранить первоначальный crash evidence, новые итоговые receipts отдельно. H03 закрывается **исправленным code + успешными actual synchronous/delayed close проверками**.

## Б2 — H02: popup-aware Escape

Исправить свои DocumentSaveWindow, DocumentRenditionSaveWindow, EditorAnnotationWindow, EditorAnnotationGroupsWindow и переданный NativeElectronicFormPrintDesktop/FormPrintWindow. Сначала actual reproduction каждого вида из9исторических failures; annotation marker/frame/text/note считать отдельными режимами. Editor-main путь теперь принадлежит А, не править DocumentEditorWindow/Surface.

Когда собственный ComboBox dropdown открыт, первый Escape закрывает popup и возвращает focus в control, **не диалог**. При закрытом popup следующий Escape выполняет исходный cancel/Close; default-No/dirty guard/CanExecute/lifetime сохраняются. Аналогично существующие DatePicker/calendar/context popup, где они действительно есть. Не проглатывать все клавиши, не использовать global hooks/foreign input. Новые helper файлы при необходимости в собственном VisualConsistency, существующие public APIs сохраняются.

Проверить actual F4/open→Escape popup only→focus→Escape dialog, Enter в multiline и dropdown, Tab/ShiftTab, parent/child focus return и close while pending. В RU и EN/ET на доступном own foreground. Не заменять failed native input успешным UIA fallback без отдельного статуса. Прежние supervisor Success=true при recorded keyboard failure не считать PASS.

Для foreground использовать безопасный принцип из A follow-up source0757ef1863c58f40c009307789a3933f1e434f61: verify owned HWND/PID/session→UIA root.SetFocus→проверить actual foreground, controls ограничить window ancestor. Изучать pinned source разрешено, **не импортировать всю A ветку**; адаптировать свой runner. Без ALT/AttachThreadInput hacks, бесконечных retries/timeout inflation или чужого cleanup. Реальная недоступность foreground — точный gate, прочие исправления завершить.

## Б3 — H01 и найденные нестилизованные элементы

NativeElectronicFormPrintDesktop.cs целиком передан тебе (base blob05b6ed674f3d905f33a79ae5c288ca47679668b1 в обеих ветках одинаков). Применить native-form-print-style.patch и H02 fix к вложенному chooser. Сохранить renderer/catalog/supportPredicate/child preparation ownership/неповторяемость печати и existing public constructors. Никакой реализации HTML renderer или изменений SQL/report authority.

Проверить unsupported и supported controlled chooser, child close/preparation release, renderer failure/cancel и отсутствие physical output. Реальный внешний renderer/driver не требуется для controlled integration.

**UI09-RECOVERY-BUTTON:** в DocumentArchiveReviewWindow recover action «Проверить исход…» остался bare Button, пока confirm/cancel используют ActionButton. Довести его styling/localization/focus/disabled/visibility/command binding без потери recovery semantics. Проверить actual recovery view с длинным текстом.

Пройти остальные виды в своей inventory на действительно пропущенные bare buttons/неприменённые styles, tight widths/overlaps, minimum size, default/hover/pressed/disabled/focus. Не заменять все toolbar/compact/rich-text formatting controls размером87×27 без source reason. Системный template/source colors/artwork и принятое25/75 split сохраняются. Не произвольный redesign.

## Б4 — закончить локализацию и доступность

После48caption additions остались body/status/actions на русском в EN/ET, в том числе draft «Не сохранять» и recovery completion labels. Inventory/source review каждого static UI literal в своей области: titles, кнопки, labels, column headers, source-controlled status/error/empty messages. Использовать существующий UiTextCatalog/Mark/SetStatic, без второй системы или глобального обхода. User/document/SQL/provider text не переводить; dynamic business outcome определяет А, у тебя лишь presentation of source-known keys. Если text contract отсутствует, exact handoff; не править A Core наугад.

А сейчас реализует actual UI routes, заранее обработать source keys:
- «Сканировать в текущий документ…» / Menu.ScannerAdd;
- «Сбросить колонки…» / Menu.ResetColumns;
- «Справка…» / Menu.LegacyHelp и существующее «Справка»;
- «Масштаб по выделению» / Editor.Menu.ZoomSelection;
- «Сохранить выделенный фрагмент…» / Editor.Menu.SaveFragment.
В своей ветке разрешены caption data и literal translation checks; actual menu registration уА. Не менять его transferred view files. Новые ключи его remaining workflows — exact handoff, без выдуманной семантики.

71empty peer-name rows и108missing association rows **разобрать по реальным controls**, а не назвать все автоматически нарушениями. Исправить доказанные пустые action/input names, Label.Target/LabeledBy и focus traversal в своих views; Name не должен быть пустым/устаревшим после language switch. Meaningful Name без LabeledBy не требует фиктивной связи. Screen-reader acceptance заявлять лишь если реально проверен, UIA assertions отдельно.

## Б5 — закрыть visual evidence gaps

Для изменённых view/mode:
- лично просмотреть actual before/after production HWND images на synthetic fixtures, ordinary/min size/long RUENET/empty/disabled/error/partial/Unknown states;
- пересмотреть159capture-only final images, когда они действительно нужны для текущей изменённой формы: отметить exact image reviewed либо снять актуальное после fix. Старый image с прежним кодом не подтверждает новый;
- immutable source legacy Designer/resx/artwork сравнение; actual paired legacy runtime — только если реально доступен. SOURCE_REFERENCE честно сохраняется при отсутствии запуска legacy;
- actual native96 обязателен в доступном окружении.125/150/200 только доступный независимый монитор/VM, не менять общий desktop/DPI/сеансы. Недоступный native mode с измерением и воспроизводимой командой остаётся BLOCKED_ENV; raster supplement не PASS.

Transferred MainWindow.Layout/DocumentEditorSurface/DocumentEditorWindow/DocumentSaveStandWindow теперь уА. Их не править; прежние ошибки и source observations передать конкретно. H04 safe demo seam А завершит у себя; отсутствие его нового root в твоей отдельной ветке не мешает закрыть все остальные доступные формы. Не merge его ветку ради картинки. Новые screenshots/close checks для root сдаёт А; твой matrix фиксирует exact external-to-this-branch status.

## Итог

Обновить собственный inventory/findings/keyboard/dpi/image review-index в docs/ui-parity/completion-r2-2026-10-10/. Каждый H01/H02/H03/H05/UI09-RECOVERY-BUTTON→fix SHA+actual proof или точный остаток. Количество native/input/fallback/failures отдельно, без «255passed». Конечные binaries/source/tree/hashes и normal owned cleanup.

Новые docs/audits/agent-b-ui-completion-r2-2026-10-10/report.md и report.json. Старые09 reports/evidence не переписывать. Source contract audit теперь должен разрешать **объявленные H02/H03 functional deltas** поимённо; не отключать проверку остальных handlers целиком. Affected build/tests/GUI, no full suite/benchmark/fax suite/new publication.

Факсы не трогать; если fax coupling реально блокирует non-fax UI, exact finding А, который делает минимальную изоляцию. Обычный push только своей B ветки, затем остановка для review. Никакого merge/integration push и повторного MERGE-ONLY-09.
