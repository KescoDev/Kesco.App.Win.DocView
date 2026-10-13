# Б58 — завершающий workflow panel handoff
Ветка codex/agent-b-pdf-navigation-sql-57-2026-10-13. Продолжить после cb56079f0525fddf9d2c1967846d845542d1f2cf только это дополнение; прежний stop-after-report снят для указанного scope.
[Review Б58](../audits/premerge-review-58-2026-10-13/agent-b-followup-review.md). R58-03 и основные producer hooks приняты scoped.

## 1. Ровно два пропущенных Core workflow VM
В src/DocView.Presentation.Core/ElectronicForms/ElectronicFormCreationViewModel.cs:
- TypesAsync/ContractsAsync — using DatabaseActivity.RoutePanel(this, "List") внутри actual операции до service SQL.
- NewAsync/ChildAsync/RecheckAsync — привязать подготовку/проверку/open к соответствующей зарегистрированной Browser либо List панели по реально выполняемой фазе; metadata выбора договора должна показывать ожидание над видимым chooser, browser preparation/show — над своей browser панелью. Зафиксировать mapping без blanket route на всё окно.
В src/DocView.Presentation.Core/ElectronicForms/ElectronicFormEditorViewModel.cs:
- OpenAsync/ObserveAsync/RecheckAsync — actual execution route на this, "Browser"; вложенный preview refresh сохраняет собственный Content route.
Обязательно direct initialize, кнопки/пагинация и повторная проверка сохранения, cancel/ошибка/reader cleanup. Не держать route только вокруг enqueue; не использовать ElectronicFormViewModel вместо двух workflow VM. Не добавлять SQL/retries/deadlines. А1a9b5379d9f8507a2cdad4fc77ac99084079fa68 уже binds editor/creation Browser/List и owns visual registration. Б эти WPF owner файлы не меняет.

## 2. Узкая проверка
Bound VM+unrelated outer route → actual service/provider callback видит правильный GUID; начальное чтение/пагинация/prepare/observe/recheck, release и cancellation-ignoring cleanup. Проверить queued caller isolation там, где реально есть очередь. Добавить meaningful regressions на отсутствовавшие маршруты, не повторять178/5-run/Full автоматически.
А получает новый immutable source SHA и на финальном combined снимке проверяет actual standalone main/child workflow list wait до browser.Show и native loading/release после него. Старые MSHTML fixtures с вручную зарегистрированными controls эту дыру не покрывают.

## 3. Завершить передачу native icon
Новый frozen handoff А:
https://github.com/KescoDev/Kesco.App.Win.DocView/blob/1a9b5379d9f8507a2cdad4fc77ac99084079fa68/docs/handoffs/agent-a-58/panel-registration.md
Использовать оригинальный multi-frame ICO из src/DocView.Presentation.Wpf/Assets/Shell/DocView.ico. Б owns native BrowserHost/LegacyHost window hooks; shared browser csproj/resources edits применяет А по точному patch Б. Не менять csproj вдвоём. Нужный resource logical name/embedded vs linked режим согласовать в этом patch; текущий WPF resource DocView.LegacyIcon не является автоматически ресурсом browser assembly. Нативные top-level popup icons также учитывать. Не выдавать непроверенный CEF runtime за PASS.
В таблице B producers координатор исправил описку: signatures producer — DocumentSignaturesViewModel, не DocumentSignaturePanelViewModel. Сохранить правильный контракт.

## Завершение
Те же ownership58, protected host не читать/менять/хешировать, SQL120/frozen deadline/default Managed/cacheOFF/base-only/fax pause сохраняются. Own branch only, без merge/integration push/force/reset/clean/rebase. Для validation использовать frozen A1a9b5379 + свои source/test изменения в отдельном временном checkout по правилам58, manifest exact pins обязателен; не коммитить чужой product.
Обновить B58 report и handoff новым source pin, какие методы/роли проверены и результаты. А продолжает свои stamp/dirty-owner проверки независимо и финальный combined после вашего pin. Публикация этого дополнения не запускает процессы и не назначает дистрибутив.
