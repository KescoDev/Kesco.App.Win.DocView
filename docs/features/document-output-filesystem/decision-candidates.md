# B14.03: кандидаты для shared DIV перед интеграцией

Это не второй DIV registry, а source/effect/check передача Agent A. Root
`docs/legacy-divergences.md` не менялся; production UI не подключён. Делегация
пользователя действует, но решение до изменения рабочего поведения фиксирует А
в единственном реестре. Подробный source map — B14.02 legacy-analysis.

| Кандидат / источник | Рекомендация и последствия | Исполненное evidence / оставшийся gate |
| --- | --- | --- |
| F01 CreateDownloadControl.TryToDownloadFile + WriteFileBytesToFile (Create/Exists success) | Same-directory finished staging, no-overwrite commit, exact receipt вместо Exists; чужой existing файл не изменять при race. Изменяется legacy ошибочный success/truncation, production wiring требует DIV. | Real reopen/hash, occupied file/directory/case/junction, forced race/4-writer, short/extra/fault cleanup — PASS. Native codec fidelity не этим transport. |
| F02 MakeDownloadTask/FinishDownloadOperations partial batch | Сохранить порядок, continue после known failure с confirmed cleanup, без rollback. Cleanup Failed/TimedOut quarantine, any ProtocolViolation/Unknown fail-stop. Не накопить новые ресурсы после ошибки; recovery только release, не publish. | R1/R2 suites + ten-repeat resource evidence PASS, подтверждённый Published не теряется. Новая защитная stop policy before UI wiring в DIV. |
| F03 Legacy no CancellationToken / downloadStarted | Finite owned async stream jobs, cancel before commit, retain Published after confirmation. Adapter deadline и caller cancel разные; нет abandoned writing job. | Prepare/copy/guard/precommit/late cancellation, cleanup deadline/recovery, busy/close adversarial tests PASS. Cooperative native local kernel, не forced native kill. |
| F04 BuildFileToSendName + OS RepairDocumentLinkNameForFileSystem | Automatic projection до plan, custom не молча repair/truncate. Windows restrictions только Infrastructure. Conservative long-path gate явный; invalid/reserved/trailing empty extension refused. | Cyrillic/earlier extension/main/nonmain/custom, invalid/control/reserved/LPT²/long/case PASS. Full arbitrary long paths не поддержаны. |
| F05 Editor CopyPlainImageSafeThread/SaveImageSafeThread vs Download overwriteFiles=false | CopyName для single/batch Download. Не переносить Yes/No replace/decline/editor сценарий в current Download plan без отдельного assignment. | Existing base/copy_1/copy_2, no-overwrite races PASS; replace/skip/cancel-on-collision остаются gated. |
| F06 LogDownloadDALC.Log / MakeDownloadTask / BuildMark | Сохранить server-visible audit до подготовки архивной метки/output, только исходные пять client insert targets. Не добавить employee/save-time writes, не поменять SQL workflow на after-output или compensation. Local no-audit. | Domain/Application admission checks PASS на обозначенных fixtures. Real IDs/query/mark/read pattern/native fidelity остаются у А; нет SQL proof. |
| F07 Network acknowledgement ambiguity | Unknown только неподтверждённый commit/port violation; не retry/replay автоматически. Retain bounded evidence, explicit process-local reconciliation по pinned volume/file ID + hash. | Contract fake Unknown и injected local acknowledgement loss/move/no-move PASS. UNC/SMB/cloud/process crash не представлены как PASS. |
| F08 Destination capability/ownership | Explicit trusted unsynced fixed local destination registration, закрытие не удаляет target, active reservation удержана до cleanup. Reject unknown remote/reparse roots. Hostile directory/ancestor replacement вне local contract. | Missing/disposed/lost roots, concurrent registration close, resource caps, owned off-context native operations PASS. Production picker capability/source hold integration gate. |

B14.01/02 captures/graphs/rights и raw reason сохранены. Никаких Email/Print,
archive save coordinator, дополнительного DB workflow/schema или startup wiring.
