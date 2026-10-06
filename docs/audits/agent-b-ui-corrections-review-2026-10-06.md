# B-UI-01-C — review исправлений, 06.10.2026

## Решение
**CORRECTIONS_ACCEPTED / VISUAL_WORK_PARTIAL.** BUI-R01 и BUI-R03 закрыты; требование доступной доставки evidence BUI-R02 выполнено. Полное визуальное соответствие всех форм и shell НЕ принято.
Проверены product `ecf855038a8e9feff814cbf0a724a796c9a9fb83`, tested source/tools `7b2ad12ea6b607ad89b6a51b4a496a4df3a66183`, immutable report/evidence `9d00a6470a7f5e92ef61c0bdb134639611c61c76`, HEAD `3d24fb9f1e56c2707dbb582a4b1ff80fd4068841`.
[Handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/3d24fb9f1e56c2707dbb582a4b1ff80fd4068841/docs/ui-parity/handoff.md), [corrections](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/corrections.md).

## Source и provenance
- Единственная новая product correction — FolderRuleEditorWindow: nameSection возвращён в heading, Grid/shared rows сохраняют нижнее визуальное положение и исходное наследование enabled. Новая IsEnabled binding удалена; Render/handlers/commands/ViewModels не изменены.
- После tested source исполняемый код и инструменты не менялись; последующие изменения — docs/evidence/coordination. Report теперь различает историческую local-only фазу и разрешённую публикацию.
- Изучены sanitized final-state receipt (clean source, hashes, native exit, measured 96 DPI, Tab sequence) и Properties guard receipt Allowed=0. Это показания исполнителя; Windows/GUI здесь не запускались. 24 regressions перекрывают прежние 214, не новый суммарный count.
- Native busy/chooser cancellation и Tab order не подтверждаются одной картинкой, но source inheritance исправлен, screenshots согласуются с reported states.

## Реально просмотренные изображения
Независимо просмотрены 16 оригинальных PNG из pinned evidence, не все 73. Все ссылки ниже сохраняют B commit; картинки не копируются в integration.

- [rule-states/final-states/idle.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/rule-states/final-states/idle.png)
- [shell/baseline-full-after-wait/work-normal.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/shell/baseline-full-after-wait/work-normal.png)
- [shell/layouts-focused-current/work-normal.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/shell/layouts-focused-current/work-normal.png)
- [shell/layouts-focused-current/work-minimum.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/shell/layouts-focused-current/work-minimum.png)
- [shell/messages-layout-current/messages-1.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/shell/messages-layout-current/messages-1.png)
- [shell/messages-layout-current/messages-2.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/shell/messages-layout-current/messages-2.png)
- [rule-states/final-states/busy.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/rule-states/final-states/busy.png)
- [rule-states/final-states/chooser.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/rule-states/final-states/chooser.png)
- [rule-states/rule-editor-postcommit-warm/rule-editor-minimum-long-name.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/rule-states/rule-editor-postcommit-warm/rule-editor-minimum-long-name.png)
- [rule-states/baseline-states-final/idle.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/rule-states/baseline-states-final/idle.png)
- [dialogs/before/Catalog/artifacts/source-grouping-dialog.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/dialogs/before/Catalog/artifacts/source-grouping-dialog.png)
- [dialogs/final/Catalog/artifacts/source-grouping-dialog.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/dialogs/final/Catalog/artifacts/source-grouping-dialog.png)
- [dialogs/before/SourceEditors/artifacts/10-printed-form-chooser.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/dialogs/before/SourceEditors/artifacts/10-printed-form-chooser.png)
- [dialogs/final/SourceEditors/artifacts/10-printed-form-chooser.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/dialogs/final/SourceEditors/artifacts/10-printed-form-chooser.png)
- [dialogs/before/SourceSearch/artifacts/01-source-search-composition.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/dialogs/before/SourceSearch/artifacts/01-source-search-composition.png)
- [dialogs/final/SourceSearch/artifacts/01-source-search-composition.png](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/evidence/b-ui-01-corrections-20261006/dialogs/final/SourceSearch/artifacts/01-source-search-composition.png)

До/после rule idle визуально сохраняет компоновку; busy/chooser показывает disabled name; минимум оставляет name и Save/Cancel видимыми. В минимальном rule screenshot справа видны тесные/частично обрезанные chooser-кнопки у scroll area — **BUI-V04**: проверить геометрию и исправить в рамках визуала, без изменения поведения.
Группировка/printed form/search сохраняют узнаваемую структуру, различия шрифта/фона видны. Это сравнение двух WPF состояний, не legacy executable.
Shell normal/minimum демонстрирует многочисленные текстовые кнопки image toolbar, тесный список документов и clipping сообщения. В боковом режиме текст сообщений разбит до коротких фрагментов. Эти существенные области не объявляются завершённой parity.

## Открыто и передача
- S01–S03 (content/message/commands), S04 maximize, S05 split/persist и F06/cold startup остаются OPEN. Splitter source risk подтверждён: track1 PreviousAndNext соседствует с message track2, а документ в track4; runtime root cause ещё нужно установить.
- Toolbar.Properties available-factory route остаётся BLOCKED_STAND_GUARD. Нельзя обходить guard/reseed/менять SQL ради визуального PASS.
- Legacy binary/source equivalence/startup config и native125/150/200% отсутствуют: SOURCE_REFERENCE_ONLY, не runtime parity. Не требовать бесконечных повторов в недоступном окружении.
- Следующий этап А получает четыре shell files с сохранением B изменений. Б их замораживает; shared LegacyParityVisuals helper тоже неизменяемый.
- [B-UI-02](../tasks/agent-b-metadata-legacy-ui.md) — готовые свойства/права/связи плюс оставшиеся визуальные диалоги и BUI-V04. Формы шестёрки совпадают с общей принятой development-базой; не передаются новые функции/merge/native wiring.
- Новые снимки остаются B review evidence и исключаются из итогового дерева integration/main. Эта приёмка correction не выполняет merge и не принимает весь предыдущий visual batch.

Publication recheck: новый HEAD `420b52dc212beec4d9150468a2b789e3cb3e3129` содержит только metadata/evidence links и integration-exclusions.csv/md. Product/tests/tools/images не изменены. Эти документы сохранены в B при выдаче задания; список исключений нужно сверять с фактическим tree при будущем merge.
