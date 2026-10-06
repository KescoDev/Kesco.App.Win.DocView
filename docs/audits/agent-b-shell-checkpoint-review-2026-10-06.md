# B-UI-01-SHELL — review опубликованного checkpoint, 06.10.2026

## Решение
**NOT_ACCEPTED / corrections_and_evidence_required.** Текущий B-UI-01 продолжается с приоритетом SHELL; следующий batch не выдан.
HEAD `5d633ad579fece53e6e413256bb3849db3444e5d`, shell `9730f1e5150d80c703340c3a9cb81f14a426065d` → `477fc8bf52c619718d22b29fe870a3f1e7c7014b`. История первого dialog checkpoint сохранена. Merge координаторских документов не означает исправление замечаний.

## Независимая проверка
Просмотрены новые production patches и полная MainWindow.Layout.cs, актуальный FolderRuleEditorWindow.cs, handoff/comparison/validation и manifest. Новые изменения находятся в трёх разрешённых MainWindow views и комментарии local helper; Display.cs не изменён. Shared resources, ViewModels, handlers/SQL не переписаны.
Properties toolbar использует существующий menu Command без второй регистрации. Это ограниченное представление уже имеющегося действия, не разрешение добавлять команды/менять predicates. Enabled path с реальным доступным properties factory ещё нужно подтвердить: disabled demo проверяет лишь недоступный вариант.
Toolbar wrapping, размер minimum, шрифт/иконки — реальные исходниковые изменения, но их визуальный результат координатор не видел.

## Незакрытые замечания
- **BUI-R01 OPEN**: nameSection.SetBinding(IsEnabledProperty, new Binding(nameof(IsEnabled)) { Source = heading }) всё ещё в FolderRuleEditorWindow.cs. Новая functional binding по-прежнему вне scope Б. Исправить структуру с прежним наследованием disabled-state/Tab либо запросить точную передачу А; простое удаление binding с потерей busy/chooser защиты недопустимо.
- **BUI-R02 OPEN**: 38 PNG перечислены внутри `%TEMP%/docview-b-ui-01-shell-20261006`; доступных координатору изображений не представлено. ActualInspection означает просмотр Б. Хеши/наличие файлов/GUI PASS не являются нашим visual review. Дать безопасный доступный curated synthetic bundle; raw production данные не публиковать. Matched legacy runtime отсутствует — SOURCE_REFERENCE_ONLY.
- Clean committed build/GUI provenance ещё нужна для corrected конечного состояния: final GUI указаны на ef8b9af с dirty tree, впоследствии committed 477fc8b. Это не exact clean-commit runtime run. Историю честно сохранить; после R01 выполнить focused post-commit checks с исходным SHA и binary/tool fingerprints.
- **BUI-R03 OPEN**: handoff одновременно описывает опубликованные 477fc8b/HEAD и текущее «local/no-push». Историческую просьбу не стирать, но текущую публикацию и незаконченный статус обозначить однозначно.

## Запросы Б к владельцу
BUI-S01 (image controls), S02 (MessagePane clipping), S03 (неполный toolbar/status contract) зарегистрированы как незавершённые A-owned области. Они не объявлены допустимыми visual отличиями.
BUI-S04 repeated maximize: baseline/current FAIL по отчёту; причина application versus automation не установлена.
BUI-S05 splitter: runtime drag/fraction=0.25 подтверждён только отчётом. Source review подтверждает конкретный риск: main splitter track 1 / PreviousAndNext непосредственно соседствует с message track 2, который бывает нулевым, а основной документ находится в track 4. Это основание для owner investigation, не независимо воспроизведённый диагноз.
S04/S05 остаются открытыми; Layout.cs/Display.cs всё ещё reserved Б для визуала. А не получает разрешения менять их из этого review. Для функционального исправления нужна отдельная exact-file передача после сохранения/заморозки соответствующих изменений Б; такие дефекты нельзя закрыть зелёным retry.
BUI-F06 OPEN; успешные отдельные повторения его не устраняют.

## Runtime limits и продолжение
Reported GUI 17/17, затем focused 6/6 (пересечение, не 23 уникальных), 63 regressions пересекаются с прежними 214. Новые resize/splitter scenarios FAIL сохранены; отдельный message-placement PASS их не закрывает. Windows/SQL/GUI координатор не запускал; изображения самостоятельно не просматривал.
Выполнить [конкретное продолжение](../tasks/agent-b-shell-checkpoint-corrections.md). Все 40 reservations сохраняются. Новые формы А пока не переданы; source-only checkpoint не даёт полной visual acceptance.
