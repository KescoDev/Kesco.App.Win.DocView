# CODEX Agent B — независимый B14 DocumentOutput planning

> Историческое задание B14.01 завершено. Актуальная работа:
> [B14.03 filesystem/hardening/tests](../tasks/second-agent-b14-filesystem-hardening-8h.md).
> Расширенные границы adapter/tests задаёт B14.03. По последнему разрешению
> обычный push в свою ветку разрешён исполнителю:
> [agent-branch-workflow.md](../tasks/agent-branch-workflow.md).
> Источники и результаты старого этапа остаются историей.

Дата аудита: 2026-10-05  
Базовая ветка: `codex/docview-rewrite`  
Проверенный HEAD перед созданием этой ветки: `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`  
Рабочая ветка агента: `audit/codex-agent-b-b14-output`

## Роль

Ты — **Agent B / Forward B14**. Твоя задача — независимо развивать только новый
чистый срез B14.01: source-backed модель выбора и планирования вывода документов
(`OutputSelection -> OutputPlan`) без транспорта, без SQL/DB side effects, без
WPF, без интеграции в B13 и без изменения уже перенесённых B00–B13 файлов.

Agent A параллельно исправляет существующую миграцию B00–B13. Твои изменения
должны быть merge-independent.

## Жёсткая файловая граница

Разрешено создавать/менять **только**:

- `src/DocView.Domain/DocumentOutput/`
- `src/DocView.Application/DocumentOutput/`
- `docs/features/document-output-planning/`

Запрещено менять что-либо вне этих каталогов, включая:

- `AGENTS.md`;
- `README.md`, `docs/README.md`;
- `docs/migration-*.md/csv`;
- `docs/legacy-divergences.md`;
- `docs/audits/*`;
- `tests/*`, `tools/*`;
- solution/csproj/props/targets;
- Presentation/WPF/Infrastructure/Persistence/DataAccess/Imaging/Browser/Simulation;
- весь `DocumentSave`, `DocumentEditingSession`, B13 runtime;
- каталоги/файлы Agent A.

SDK-style проекты уже подхватят новые `.cs` автоматически — project files не трогай.

Если для реализации якобы нужно изменение вне области — **не делай его**.
Зафиксируй dependency/handoff для интегратора.

## Обязательные источники

Перед кодом прочитай:

1. `AGENTS.md`;
2. `docs/migration-agent-plan.md`, раздел B14;
3. `docs/tasks/second-agent-b14-output-planning.md`;
4. `docs/architecture.md`;
5. `docs/features/document-editor-output-options-assignment.md`;
6. релевантные B12/B13 contracts только read-only;
7. legacy source:
   - `Kesco.Lib.Win.Document/Dialogs/SendDocumentsFromArchiveDialog.cs`;
   - `SendDocumentsFromArchiveDialogExtensions.cs`;
   - соответствующие `.resx`;
   - `DocumentModelToSend.cs`;
   - `DocumentModelItemToSend.cs`;
   - `CreateDownloadControl.cs`;
   - `SendRightsHolder.cs`;
   - `DocImageToSendDALC.cs`;
   - вызовы `SendDocumentsOut` из MainForm/SubForm/DocControl — найти полную цепочку.

Legacy читать как source-of-truth, но не переносить WinForms/UI state внутрь Domain.

---

# Шаг 0. Зафиксировать branch/base

Перед изменениями:

- `git status --short`;
- записать текущий branch/head;
- подтвердить base `697eb9adb428ae5c7181f2f6bc8232f6cc042b7f`;
- убедиться, что diff вне разрешённых каталогов = 0.

Не rebase/cherry-pick Agent A.

---

# Шаг 1. Полный source-analysis B14 до кода

Создай:

`docs/features/document-output-planning/legacy-analysis.md`

Документ должен проследить end-to-end:

- кто создаёт набор документов/изображений/страниц;
- archive source vs local registered source;
- порядок document/image/page после edit/selection;
- `ValidImages`, `HaveToSend`, fragment/selected pages;
- PDF/TIF и output format selection;
- color/monochrome, annotations, stamps;
- source/raw display name, generated basename, extension, image index;
- linked/related docs;
- правила Email / Download / Print **отдельно**;
- min/max/aggregate rights и mixed-rights набор;
- empty selection / no eligible pages;
- какие факты являются snapshot, какие должны recheck непосредственно перед
  фактической выдачей;
- database reads/writes/audit только документировать, не реализовывать;
- ошибки, cancellation, duplicate UI submit;
- exact legacy file/method references.

Проверь кодировки legacy файлов. Не строить выводы по mojibake.

Создай рядом:

`implementation-assignment.md`

Сначала описать contract, затем писать код.

---

# Шаг 2. Спроектировать чистую Domain-модель

В `src/DocView.Domain/DocumentOutput/` создать минимально необходимый,
framework-neutral набор immutable types.

Ответственности, которые должны быть представлены явно:

## 2.1 Source identity

Различай:

- archive document/image source с реальными legacy IDs/revision facts;
- local registered source без выдуманных DocId/ImageId;
- точную stable identity selection item;
- source revision/freshness marker, если source подтверждает такой concept.

Не хранить OS path/native handle/stream/pixels в Domain.

## 2.2 Selection vs Plan

`OutputSelection` — пользовательский draft/snapshot выбора.

`OutputPlan` — validated immutable plan, который:

- фиксирует точный состав;
- фиксирует ordering;
- фиксирует included pages/fragment;
- фиксирует output format/options;
- фиксирует transport intent/reason;
- не меняется при последующих UI edits;
- не является authorization receipt на внешний выпуск.

## 2.3 Rights

Не вводить общий `CanSend`.

Отдельно выразить как минимум capabilities для:

- Download/Save to disk;
- Email;
- Print.

Если legacy имеет дополнительные distinctions — сохранить их.

Plan builder должен уметь вернуть typed refusal/review requirement для mixed or
revoked facts.

## 2.4 Page/output options

Переиспользовать уже существующие нейтральные editing/output contracts **только
read-only reference/dependency**, если они доступны через текущие project refs и
не требуют изменения существующих файлов.

Не создавать второй image graph/codec/raster model.

Представить source-backed:

- all/selected pages;
- explicit page order;
- fragment;
- annotations/stamps policy;
- color/monochrome;
- target format;
- raw user requested name vs derived safe logical basename.

OS filename/path validation и collision policy не притворять portable Domain
семантикой, если source этого не подтверждает.

## 2.5 Bounds

Добавь source-justified reasonable bounds:

- number of documents/images/pages in one plan;
- raw name length if legacy/source provides limit;
- invalid enum/range/duplicates;
- duplicate stable identity;
- page outside source range;
- excluded image/page;
- impossible fragment.

Никаких bitmap/file buffering.

---

# Шаг 3. Реализовать чистые правила построения плана

Domain/Application должны обеспечивать deterministic linear-ish processing.

Не делать O(N²) lookup при больших page sets, если можно построить dictionary/set
один раз.

Обязательные behaviors:

1. Preserve source order where legacy does.
2. Preserve explicit user order where legacy does.
3. Reject false-success empty output.
4. Не silently drop denied items, если source требует whole-request refusal/review.
5. Если legacy допускает partial eligible subset — source-proof это отдельно.
6. Distinguish:
   - invalid selection;
   - stale/review required;
   - rights denied;
   - unsupported capability;
   - valid plan.
7. Raw user-visible name не нормализовать/trim/rewrite без source rule.
8. Derived logical filename не должен становиться arbitrary path.
9. Stable plan captures exact options/facts revision.
10. Plan itself не пишет settings/audit и не запускает render.

---

# Шаг 4. Application orchestration — только если действительно нужно

В `src/DocView.Application/DocumentOutput/` разрешено:

- narrow neutral port для получения **facts**, если plan нельзя построить только
  из входного immutable snapshot;
- source-backed plan review service;
- typed result/diagnostics;
- cancellation/deadline только для настоящего async external facts read.

Запрещено:

- SQL provider;
- file IO;
- render/export;
- Email/Print transport;
- WPF/dialog;
- timer/background service;
- fake Task.Run для CPU-only work;
- B13 coordinator calls;
- saving output preferences;
- database audit.

Если нужен ILogger, используй current safe logging conventions и не логируй
person/document names, path, recipient, contents, raw exception.

---

# Шаг 5. Decision candidates без изменения общего DIV

Если source показывает расхождение, требующее бизнес-решения или server-visible
изменения, создай:

`docs/features/document-output-planning/decision-candidates.md`

Для каждого:

- source behavior;
- проблема;
- рекомендуемый новый behavior;
- почему;
- влияет ли на server contract/DB;
- что блокируется до решения.

**Не меняй** `docs/legacy-divergences.md` и не реализуй новое поведение до того,
как основной интегратор внесёт принятое решение.

---

# Шаг 6. Acceptance matrix вместо преждевременных тестов

Не менять `tests/` и `tools/`.

Создай:

`docs/features/document-output-planning/acceptance-matrix.md`

Строки должны покрыть:

- single doc;
- multi-doc order;
- multiple images;
- selected page subsets;
- duplicate pages;
- no pages;
- fragment;
- PDF/TIF selection;
- color/mono;
- annotations/stamps;
- archive/local mixed source if source allows;
- related docs;
- mixed Download/Email/Print rights;
- revoke/stale facts;
- raw names/extensions;
- multi-image name collision;
- invalid/unknown enum;
- oversized selection;
- cancellation/facts failure;
- deterministic plan snapshot.

Для каждой строки:

- source evidence;
- input;
- expected output/refusal;
- future test layer: Domain/Application/SQL/GUI/integration;
- whether native/external capability required.

---

# Шаг 7. Existing build/regression only

Разрешено запускать существующие проверки, которые не требуют изменения tests:

- Release build;
- ArchitectureTests;
- MvvmTests;
- существующие relevant editing/output tests, если они compile/run без изменений.

Не запускай внешнюю почту/печать/production.

Если build ломается из-за того, что новый тип требует изменение project ref —
сначала докажи, что текущая dependency direction действительно недостаточна.
Не меняй csproj: зафиксируй blocker и спроектируй типы внутри доступной границы.

Focused format — только твои новые `.cs`.

---

# Шаг 8. Handoff

Создай:

`docs/features/document-output-planning/handoff.md`

Обязательно:

- branch/base/head;
- local commits;
- созданные файлы/public contracts;
- legacy source map;
- точная реализованная семантика;
- неизменённые/отложенные areas;
- decision candidates;
- acceptance matrix summary;
- build/existing regression results;
- performance characteristics algorithmically (complexity/bounds);
- integration notes для будущего B14 WPF/Imaging/transport;
- список blockers;
- подтверждение: diff outside three allowed roots = **0**.

## Definition of Done Agent B

Работа завершена, когда:

1. source-analysis B14 воспроизводим;
2. Domain selection/plan model source-backed и immutable;
3. разные transport rights представлены отдельно;
4. page/order/name/options semantics не выдуманы;
5. нет DB/file/WPF/transport side effects;
6. no fake archive IDs/local paths in Domain;
7. acceptance matrix готова для интегратора;
8. decision candidates не подменяют общий DIV registry;
9. build/existing architecture regressions проходят либо blocker описан;
10. ни один файл вне трёх разрешённых каталогов не изменён.
