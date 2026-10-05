# Agent B — source review B14.03

Дата: 06.10.2026. Решение: **changes requested; новый функциональный этап не назначается**.
Проверенный completion: [95464ffb300c64f56ecb0b114344b0977d48da1c](https://github.com/KescoDev/Kesco.App.Win.DocView/commit/95464ffb300c64f56ecb0b114344b0977d48da1c).
[Handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/docs/features/document-output-filesystem/handoff.md),
[task](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/docs/tasks/second-agent-b14-filesystem-hardening-8h.md),
assignment 03f9c6465528a5dc0377772a63ab859535798a99.
Изолированный implementation diff: coordinator HEAD
2eac9c8a5cd6e8d9bae2dd2a5b7f29b2cffbe3b2 → 95464ffb300c64f56ecb0b114344b0977d48da1c.
B14.02 completion 51a8f67ff50801bd152cf358c31a18e50c30c16e уже был проверен;
это review именно нового filesystem handoff.

## Уровень доказательств

Независимо: read-only GitHub compare, полный current source изменённых файлов,
test source/matrices/lifecycle/performance docs, актуальные инструкции обеих веток.
Локальный Python подтвердил 28 changed files, все внутри семи roots Б;
0 чужих production/test/project/tool/coordinator files. По C# Fact/InlineData
статически получается 132 quick cases и 2 Performance facts, без MemberData.
Это проверка состава source, не test discovery/run.
Исходный legacy baseline и exact gitlinks проверены: cda8bc4 → Data e04c55a,
Document cde6578. Новые adapter roots не содержат SQL/новых server calls, native
archive preparation/audit/renderer остаются отдельными owners.

Self-reported runtime: 132 quick PASS, 63 existing regression PASS, 2 Performance
PASS, Release builds, real NTFS identity/rename/hash и замеры до 1 GiB; commands
и real/injected разграничение есть в validation/performance/handoff.
Здесь Windows/.NET отсутствуют; эти прогоны **не были повторены независимо**.
Real disk-full/ACL/remote/crash/full TIFF-PDF fidelity не заявляются проверенными.

## Что подтверждается по исходникам

- Прежний R1: Execute stops после Failed/TimedOut cleanup; Retain хранит только
  destination/artifact текущего item; EnterBatch запрещает новые batches до
  recovery; Recover/Close сериализованы и successful releases не повторяются.
- Прежний R2: stop включает Publication.Issue и WorkflowIssue ProtocolViolation;
  null/binding/receipt/duplicate diagnostics покрыты adversarial cases.
- Local publisher делает bounded chunk copy, exact-length/hash validation,
  final guard и no-overwrite rename, collision recheck, не File.Exists success.
- Confirmed receipts не стираются late cancel; foreign staging replacement
  отвергается по file identity; Unknown явно reconcile и не replay.
- Ресурсные caps и actual-owned cleanup имеют существенные тесты; standalone
  artifact bridge не выдаётся за реальный B12/B13 pin/audit.

Эти полезные части сохраняются. Два нижеописанных дефекта не позволяют принять
целый B14.03 slice по его критериям lifetime/typed timeout.

## B-R1 — constructor refusal оставляет workers без владельца (medium)

[LocalDiskOutputPublisher](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.cs#L12-L26):
field initializer создаёт executor до тела constructor и limits.Validate.
[Executor](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/src/DocView.Infrastructure/DocumentOutput/BoundedDiskOutputExecutor.cs#L12-L17)
сразу запускает два PumpAsync; [pump/dispose](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/src/DocView.Infrastructure/DocumentOutput/BoundedDiskOutputExecutor.cs#L53-L62)
ждут channel до TryComplete при Dispose.

Reproduction по source: new LocalDiskOutputPublisher(new LocalDiskOutputLimits(Registrations: 0))
выбрасывает ArgumentException, но два workers уже запущены. Publisher не возвращён
caller, Dispose вызвать невозможно, channel writer не завершается. Повтор таких
отказов создаёт новые незавершённые asynchronous lifetimes без observed drain;
поведение GC не является гарантией детерминированного освобождения. Речь о retained async workers, **не**
об утверждении, что каждый навсегда занимает отдельный OS thread.
Результат выведен из control flow; runtime reproduction здесь не выполнен.

Closure: все synchronous validation до запуска owned pumps; после отказа 0 новых
live workers/resources, после valid create/dispose drained workers. Regression
должен проверять lifetime непосредственно, не только Assert.Throws или heap/GC
heuristic. Narrow technical lifecycle observation допустима только в своих roots.

## B-R2 — internal job timeout маскируется как protocol fault (medium)

[Executor deadline/mapping](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/src/DocView.Infrastructure/DocumentOutput/BoundedDiskOutputExecutor.cs#L29-L43)
отличает внутренний 2-minute timeout только когда action выбрасывает OCE.
[PublishCore catch](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/src/DocView.Infrastructure/DocumentOutput/LocalDiskOutputPublisher.Publication.cs#L114-L123)
перехватывает тот же OCE и возвращает Cancelled, даже когда caller token не cancelled.
Поэтому executor получает успешный result и не выдаёт TimedOut.
[Workflow cancellation validation](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/95464ffb300c64f56ecb0b114344b0977d48da1c/src/DocView.Application/DocumentOutput/DiskOutputWorkflow.cs#L145-L146)
при live caller/lifetime и ещё live workflow deadline превращает этот результат
в ProtocolViolation. Workflow разрешает operationTimeout больше 2 минут
(до 24h), поэтому это достижимая штатная конфигурация.

Reproduction: workflow timeout 5 минут; caller жив; CopyChunk hook первого item
await Task.Delay(Timeout.Infinite, suppliedToken); внутренний executor deadline
истекает через 2 минуты. Нет final file, cleanup успешен, но возвращается Failed/
ProtocolViolation и следующий item Skipped/NotAttempted. Intended known timeout:
Failed/TimedOut, не violation исправного caller/adapter и не Unknown.
Текущий 150ms workflow timeout test не проверяет более короткий внутренний deadline.

Closure: правильно различать caller cancellation, workflow/owner cancellation,
executor timeout и confirmed publication; внутренний precommit timeout даёт
Failed/TimedOut, cleanup заканчивается, owner Ready; следующее permitted item
может исполняться пока whole-batch deadline не истёк. Confirmed rename остаётся
Published, genuine ambiguous commit остаётся Unknown/reconcile. Не исправлять
путём удаления protocol validation или увеличения timeout до бесконечности.

## Задание и повторная приёмка

[Correction-only task](../tasks/agent-b-b14-03-lifetime-timeout-corrections.md).
Expected handoff: docs/features/document-output-filesystem/correction-handoff.md.
Сохранить original B14.03 handoff как историю; новый отчёт связывает B-R1/B-R2
с checked SHA, reproduction, repair и actual tests/results.

A-R01 в другой ветке проверен на 541242b658f11c0572b05d6b1ed0009d84226a27; A продолжает B13 desktop recovery/
stand completion в собственных roots. Б не импортирует A, не меняет Core/Wpf,
DocumentSave/Imaging/SQL/startup, общие files или ownership. Native file pin,
LogDownload-before-mark, real rights/codec fidelity, production UI, UNC/cloud,
hostile namespace/crash/SQL2008R2 остаются named gates. Новое развитие Б — только
после повторного положительного review correction.
