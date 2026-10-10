# Нефаксовая логика и legacy UI — revision35

**Действующее назначение 10.10.2026.** MERGE-ONLY-08 принят scoped: [приёмка](../audits/merge-only-08-2026-10-10/coordinator-acceptance.md). Product b35ed189fd7991d36eb6283d4ec27cf24937a6b3 не менялся; общая база обеих новых веток **ecb5ffbf9990fbf7b1323de16eba82822ac825bb**, tree **1bee05ebe4f6d19a1485b954a4fd8a244172b0b1**. Общий activation commit поверх неё меняет только документы.

| Агент | Новая ветка | Ответственность |
| --- | --- | --- |
| А | codex/agent-a-logic-completion-2026-10-10 | [Вся оставшаяся доступная нефаксовая логика](agent-a-logic-completion-2026-10-10.md), включая бывшую backend/native область Б |
| Б | codex/agent-b-legacy-ui-polish-2026-10-10 | [Доводка всех доступных нефаксовых форм по legacy](agent-b-legacy-ui-polish-2026-10-10.md), общие стили/кнопки/компоновка |

Задания опубликованы для внешних агентов; процессы автоматически не запускались. Ориентир первого большого прохода — около8часов полезной работы каждому плюс резерв2–3часа, без искусственного растягивания. Цель А — весь доступный остаток логики, Б — видимый качественный UI. Это не лимит, позволяющий бросить доступный пункт. Выполнять подряд; отдельный внешний blocker не останавливает остальные пункты. При исчерпании доступного объёма честный итог, не filler tests.

## Факсы остановлены по прямому указанию пользователя

**USER_DEFERRED_FAX_UNTIL_NON_FAX_COMPLETE.** Ни А, ни Б не реализует, не шлифует, не переводит и не проверяет новые факсовые сценарии. C08-I1 / Program recipient wiring больше не следующий шаг: отложен вместе с send/status/cancel, directory CRUD, fax settings/status/read-unread/UI и факсовыми proof. Старые B-NATIVE-CONTRACTS-FAX-08, планы wiring и старые очереди ACTIVE не действуют. Существующий код сохранять; не удалять/отключать дополнительно и не включать новые возможности. Общий build допустим; не запускать targeted fax tests. Пассивное влияние общего визуального helper не означает разрешение менять факсовые views: не добавлять специальную работу для факсов.

## Исключительное владение35

Машинный источник: [ownership manifest](non-fax-logic-ui-ownership-2026-10-10.json). Все147 существующих product paths Б перечислены явно. **Один физический файл — один владелец.** Вложенные классы и partial-файлы не дают права менять чужой файл.

- А: Domain/Application/Infrastructure/Persistence/Core (кроме non-fax caption data UiTextCatalog), native save/mutations/recovery/rendering, worker/IPC, Program, MainWindow функциональные partials, DocumentWindow, factories/interactions и логические тесты. Все эти области переданы от прежнего Б к А.
- Б: точный список Window/view/pane/layout/control/icon файлов, общие LegacyParityVisuals/LegacyDialogFrame/CompletedDialogVisuals/CommandIcons/FeatureVisuals, MainWindow.Layout, редакторские визуальные поверхности и non-fax подписи существующего каталога. Это расширяет прежний57-file whitelist; включены Save/Recovery/Editor/Output/Preferences. Код поведения в этих файлах Б сохраняет.
- А не меняет B files даже ради обработчика; Б не меняет A files даже ради отступа. Для смешанных файлов нужен exact-source handoff в собственном docs/handoffs с готовым минимальным patch/API contract и доказательством. Получатель не применяет патч в чужой ветке. Сведение выполняет координатор после обоих handoff. Это не повод ждать: продолжать доступные независимые пункты.
- Пример: NativeElectronicFormPrintDesktop.cs с вложенным chooser принадлежит А. Б рассматривает его визуал и сдаёт конкретный style/layout patch для последующей интеграции; не правит orchestration. MainWindow.Layout.cs принадлежит Б, остальные MainWindow functional partials — А. DocumentSaveWindow.cs/.Layout.cs — Б, .Directories.cs/.Lifetime.cs/native services — А.
- Новые совместные API должны быть additive, существующие constructor/command/member signatures сохранять. Не переименовывать чужие поля и не удалять helpers. Б развивает существующие style entry points; A не должен ждать новый visual API. Никакого самостоятельного импорта moving refs.
- AGENTS/state/ownership/общие CSV/DIV/ADR/task/start docs — координатор. А сдаёт изменения реестров как proposal, Б — свою UI matrix. Legacy/main/submodules/tags/protected DocumentEditingHostService.cs read-only.

## Общие ограничения и проверка

.NET10/WPF без XAML, portable Core; оригинальные SQL/query/transaction patterns и SQL2008R2 compatibility. Schema/column checks OFF, cache OFF. Независимые DS_user/doc/person/buh: HKCU SOFTWARE/Kesco first, env той же exact key лишь при отсутствии; invalid/access denied не подменять. DS_buh не пробовать. Общие diagnostics, readable log/date/run, retention<=3дня, SQL log/UI admission30s, credentials не публиковать.

ADR0007: ordinary/previous printed/remainder overwrite остаются disabled до отдельного решения о серверно-файловом контракте. Нельзя выдавать новую копию за replace, делать local CAS доказательством native concurrency, повторять Unknown/fenced intent или менять SQL schema/grants/procedures ради закрытия пункта. HTML print adapter требует точного source/отдельного решения; legacy IE POC не активировать. Реальные domain/operator/SQL2008R2, Report/EWS/devices/physical output и новая публикация остаются прежними USER_DEFERRED gates. Не делать blanket BLOCKED для доступной реализации.

Только affected build/format/tests и нужное доказательство исправленного поведения. Не повторять MERGE-ONLY-08/full suite/benchmark без новой причинной необходимости. Source review, controlled runtime, native stand, real domain и visual comparison — разные уровни. Synthetic fixtures/recording ports, zero external sends/physical effects. Отчёт обязательно exact source/tree + actual loaded binary hashes + команды/результаты/первые failures + оставшиеся gaps.

Windows runs: конечный supervisor, уникальная invocation/mutex, только свои PID/starttime/session/descendants, полный drain/exit и finally release; shared stand locks и чужой cleanup запрещены. Не менять общий DPI/display/сеансы. Raw PNG/TRX/provider dumps/private content вне Git; публиковать безопасный review index с hashes/доступными приватными путями.

Сначала сохранить local/untracked/experiments/protected files, безопасно перейти на новую remote branch; отдельный worktree при необходимости. Обычные commit/push только своей новой ветки. Без reset/clean/force/rebase, новых refs/merge/main/integration push. MERGE-ONLY-08 право А на integration завершено. Старые ветки только исторические.

## Приёмка следующего handoff

А: сверенная карта всего non-fax остатка, реальные implementation changes, targeted evidence, отсутствие скрытых неподключённых consumers и exact blocked/decision statuses.
Б: реальные исправления визуала, лично просмотренные actual before/after images, legacy source/runtime reference и покрытие всех доступных non-fax view families, сохраняющее поведение.
Координатор проверит оба pinned результата; merge и проверки интеграции будут отдельным следующим этапом. Полная production готовность этим назначением не объявляется.
