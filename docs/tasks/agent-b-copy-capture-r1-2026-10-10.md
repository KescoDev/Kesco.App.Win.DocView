# B-COPY-08-R1 — exact capture до асинхронных чтений

**ACTIVE**, только codex/agent-b-native-contracts-fax-2026-10-10. Продолжить собственный product fcff87e529323bc4e3c7b342a165053275b32054 / report ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376.

Основание: [проверка координатора](../audits/parallel-08-review-2026-10-10/coordinator-review.md), **C08-R1 / P1**. Не повторять большой audit/fax/overwrite пакет.

1. В ShowCopyAsync синхронно до первого await зафиксировать exact editor owner/key, graph revision и выбранные stable page IDs. Передать immutable snapshot через ShowOwnedAsync. Не хранить ссылку на изменяемый SelectedPages.
2. После ReadActorAsync/access.ReadAsync проверить исходную identity/revision и выбранные IDs непосредственно при CaptureArchiveSave. При изменении — объяснимый отказ без archive chooser/preparation/записи и без подмены новой версией. Не делать silent recapture. Последующая sole-consumer revision-проверка остаётся.
3. Предпочесть внутреннее исправление с сохранением сигнатуры ShowCopyAsync: тогда А уже проверяет тот же revision синхронно перед входом и дополнительных зависимостей веток нет. Если это доказанно невозможно, предложить additive optional контракт с backward compatibility и exact handoff; нельзя ослабить новый production copy route старым fallback.
4. Один детерминированный regression: actual production capture path, fresh read удержан barrier, уже запущенный shared editor action завершается и публикация доходит до view, read отпускается — отказ/0 preparation/0 archive writes, draft цел. Контроль unchanged all/selected subset, cancellation и существующий new-rendition matrix. Подмена всего ShowCopyAsync fake delegate не проверяет этот дефект.
5. Повторно проверить изменение после capture: существующий единственный consumer отказывает при несовпадении revision. Сохранить fresh authority и captured destination, selected-page semantics, no remainder/Replace.

Scope: NativeDocumentSaveDesktop.cs и узкие save/capture bridges/tests/tools, которыми уже владеет Б. Protected DocumentEditingHostService.cs не читать/не править ради исправления; shared Program/MainWindow/FeatureEntryPoints/локализация — А, read-only. Не вводить общий stand lock, произвольный dispatcher flush, delay как защиту, копирование пикселей в память или broad editor refactor. Если нужен иной файл вне scope — точный proposal вместо самовольной правки.

Отчёт: docs/audits/agent-b-copy-capture-r1-2026-10-10/report.md/json. Exact product SHA/tree, causal first reproduction/fix evidence, affected build/tests, proof provider seams, zero controlled writes on stale input, ordinary successful controlled path, own cleanup. Прежний report08 сохранить. Ordinary push своей ветки; затем handoff координатору, не импортировать moving А.

Остальные gates/ADR0007/DS/common diagnostics/cache OFF/schema OFF/protected/local/untracked/no force/reset/clean/rebase/no legacy/submodule/main/integration edits прежние. Никаких реальных SQL archive mutations, devices, domain или новой публикации ради этого regression. Только необходимые affected checks, без full suite и искусственного растягивания.
