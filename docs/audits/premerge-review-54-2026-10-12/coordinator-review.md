# Review54 — A53/B53, 12.10.2026
Поручение пользователя21:11 МСК: проверить и merge при отсутствии блоков.
**MERGE_BLOCKED: один новый source-confirmed blocker R54-01.** Integration b2fc9f36ffb008d6a3dfbd3859a2051fb5434678 не изменён.

## Проверенные pins и принятые исправления
А HEAD7bbb304cf63c0959a4eda119d3ebc7adfe93745b, product163514b5b4c9db5a98e64b1cae64be842ade959f.
Б HEAD01f262779ff5b9ae993e7966ec77c562143596c6, productb2b49c042382938e54ecf095816426d684bca809.

R53-01 **CLOSED_SCOPED**: у А удалены короткие linked timers из SQL-only forms/employee routes; mixed и queue budgets согласованы с central policy. CommandTimeout120 не размазан по UI/services. Frozen policy blob совпадает с Б. 260/260 focused tests по отчёту; actual callers/queue owner covered controlled SQL phases. Central SQL120 Б будет связан с A callers при merge. Whole-project acceptance не объявляется: inventory сохраняет непроверенные receipts/mixed boundaries, fax exceptions и последующую проверку объединённого пакета.

R53-02 **CLOSED_SCOPED_TERMINAL**: persistent bounded editor failure identity, typed session completion, terminal artifact/page refusal, healthy row retention реализованы. Regression failing-before52calls vs1;79/79 tests Managed и79/79 Native, actual editor negative checks50geometry demands по отчёту. Однако transient admission ввёл отдельный defect ниже.

Координатор проверил source diffs, новые tests и report receipts; Windows/.NET/GUI здесь не запускались. При трёхстороннем сравнении с общей базой3ef242b387322eb7a7432715a248e8c7e7212715 product conflicts отсутствуют. Пять divergent paths — AGENTS, оба START, coordination-state, B52 task; это документы координатора. Protected host blobabf9a00dd0f61be53ee2f8530d805368d6b83e76 одинаков в A/B/integration, содержимое не читалось.

## R54-01 — transient ошибки могут бесконечно повторяться внутри одного demand
Источник: Б productb2b49c0, DocumentEditorViewModel.Thumbnails.cs.
- CanRetryThumbnail разрешает transient retry через10s от записи failure (строки77–82).
- PumpAsync на каждой итерации выбирает первую row с Frame=null и CanLoadThumbnail (строки167–170).
- После временного отказа RecordThumbnailFailure записывает новый timestamp и цикл продолжается (строки196,200–206).
- Отсутствует ограничение попыток для одной страницы/physical identity в рамках текущего внешнего demand. Истечение cooldown во время работы над другой страницей автоматически разрешает повтор, хотя SetThumbnailViewportAsync больше никто не вызывал.

Детерминированный контрпример: visible=[A,B,C], C исправна; A/B каждый раз через12s возвращают transient IOException/Failed, без user cancellation и без изменения source/viewport. A отказывает наt12, B наt24; кt24 A уже остыла и выбирается снова. Затем B, A, B… C не доходит до render, completion не завершается. 12s меньше per-read30s, поэтому это не требует обхода внутреннего timeout.
[Модель последовательности](scheduler-counterexample.json) воспроизводит predicate/clock выбор восьми попыток A,B,A,B,A,B,A,B при единственном внешнем demand. Это **модель алгоритма, не запуск .NET/реального DocView**. Прямое runtime regression доказательство должен дать Б до/после исправления.

Существующий TransientEditorThumbnailRetriesOnlyAfterCooldownAndNewDemand проверяет одну страницу с мгновенным IOException и advance clock только после завершения pump. Он не покрывает истечение cooldown во время соседнего чтения. Отсутствие отдельного timer-driven retry не гарантирует отсутствие автоматического retry внутри while.
Это новый блок возможного зависания thumbnail pump/starvation, а не доказательство причины прежнего dispatcher crash или пользовательского TIFF mismatch.

## Назначение
Б продолжает в той же ветке: [B54 — bounded transient admission](../../tasks/agent-b-transient-thumbnail-corrections-54-2026-10-12.md).
А53 принят scoped; **А WAIT_FOR_B54_REVIEW**, новых product доработок этим review ему не назначено. После исправления Б — узкий review изменённых source/tests и coordinator merge при отсутствии критических дефектов, затем согласованная сборка/постпроверка А.
Не повторять весь A53 пакет, GUI48page/corpus/Full сейчас. Original dispatcher UNKNOWN_CAUSE, foreground ENVIRONMENT_BLOCKED, реальные TIFF/domain REAL_NOT_VERIFIED и POST_MERGE48PAGE_PENDING сохраняются, не являются причиной новой серии расследований.
Факсы/close122 paused, central SQL120/frozen cursor/policy/protected/local/untracked сохранены. No merge/integration/main writes агентам.
