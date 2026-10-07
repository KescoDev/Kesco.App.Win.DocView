# MERGE-VAL-02 — review опубликованного результата А, 07.10.2026

**CHANGES_REQUESTED / FAILED + mandatory BLOCKED. Исправления назначены Б по прямому поручению пользователя. А ждёт; rotation запрещён.**

Проверены head А `7808925bb6e817bb9e2812589a779171a8c22646`, его diff от c02dcc6 и handoff/receipt. Семь commits меняют16 файлов:3 отчёта и13 validation tools; src/tests/projects не изменялись. Product tested SHA `00a1dec5a33d4965c636c0ff0abdc625ad71341b`, tree71faf53856ca97d00ede6f1b06d2196e5828a011. Проверены исходники DocumentWindow, DocumentContentSurface, ThumbnailLane, DocumentWindowViewModel, guard/process harness и вызываемый image runner.

## Что подтверждено и что остаётся открытым

| Проверка | Результат review |
| --- | --- |
| Release и полный unfiltered suite | Исполнитель сообщил build0 warnings/0 errors,2194 definitions/2220 cases,2220 PASS,0 skips, SQL/save opt-ins, normal exit и652 retained instances gone. В receipt counts согласованы. Raw TRX/Windows независимо недоступны; это executor-reported, не independent run. |
| Workspace Demo | FAILED: main page3 → child page1→2 → обычное close, окно не закрылось за25 s. Cleanup не заменяет нормальное закрытие. MV02-A-01 открыт, теперь владелец Б. |
| UNC и CombinedGui | BLOCKED: Win32 AccessDenied5 при чтении identity потомка, ActualExited=null. В Combined завершён только ui-self-test из7. Retained subset cleanup не доказывает завершение unreadable потомка. MV02-A-03 открыт, теперь владелец Б. |
| DemoChildConsistency | Getter corrected; executor-reported targeted PASS. Это не закрывает отдельный Demo failure. |
| Остальные GUI | PASS/scoped PASS по отчёту: поиск, owner corrections, Sql/SqlChild, local Full/LostSave/LostDelete, native AFTER/last-line. Native screenshots остаются в TEMP; координатор их не видел. |

Product cause Demo ещё не установлен. В исходниках OnClosing синхронно вызывает финальный Close после цепочки await; Б должен проверить синхронный completion/reentrancy и каждый pending shutdown stage, включая cancellation/drain. Нельзя объявить эту гипотезу доказанной причиной по одному source review.

В process harness identity читается через Process.Handle; отказ может происходить при получении handle либо следующих kernel queries. До чтения identity объект потомка ещё не добавлен в retained set. При failed read диагностический ActualExited сам зависит от возможности прочитать Process. Поэтому subset proof недостаточен; неизвестность нельзя превращать в exited=true. Требуется отдельная проверка requested access/ownership/lifetime, а не подавление AccessDenied.

Дополнительно source review: Image* harness использует Local mutex/GUI-session inventory, хотя image runner пишет в общие C:/docView_migration/TestArchive/SmbSaveSimulator либо \\localhost/DocViewMigration_SaveSim. SQL-free не означает отсутствие общих файловых ресурсов. В correction восстановить координацию shared archive через Global lease; GUI-only Local допустим только при доказанно изолированном ресурсе. Проверить также конечность cleanup/pipe drain при неизвестном потомке; GetResult после launcher exit не должен неограниченно ждать унаследованные pipe handles.

## Достоверность доставки

Git blob SHA всех16 полученных текстов совпали с деревом А. Семь из8 FinalToolHashes совпали с опубликованными байтами; docs-only tools/validation/post-merge/README.md имеет actual SHA256 `91dd3afee064907ed51b37e00aa4da11a271c242776563fa1caf846f5b6349a3`, receipt указывает `F7A62DDECCD1CE14003AD09DC41951E30D1BA74F90355E0D6A1B0FA461C61332`. Это отдельное небольшое замечание к manifest, не runtime defect; исправить в новом supplemental receipt без переписывания исторического результата и без rerun ради README.

Raw TRX/PNG/failed-process artifacts имеют только private TEMP locators. Их hashes не означают независимой проверки contents. Partial failed UNC fixture scopes могут оставаться; cleanup/whole rollback не принят. Нет production/legacy/high-DPI acceptance, F06/catalog-worker/B14/browser gates не закрыты.

## Решение и передача

[Б — MERGE-FIX-B-01](../../tasks/agent-b-post-merge-corrections-2026-10-07.md): узкий correction batch MV02-A-01/MV02-A-03, affected regressions и завершение blocked gates. Приоритет пользователя разрешает Б функциональное исправление только в указанном scope, заменяя здесь visual-only роль. А WAITING_FOR_B_POST_MERGE_CORRECTION и не занимает стенд.

Существующая B-ветка получает exact integration product/tests/build baseline + pinned A validation tools как материал для исправления, не как accepted tooling. Это ordinary merge carrier с parents oldB `72b156b8514f1dbad532a8e3c0b923931e4a9420` и integration `4d06aa8e72d7952384060c76ab0076c805095349`. Прежние B-only docs/evidence остаются в истории исходной B-ветки по pinned SHA; в новый carrier не копируются. История всех веток остаётся. Product integration сейчас не исправляется, новой ветки нет. Transfer manifest перечисляет exact blobs.

После review Б координатор переносит только принятый patch в integration, без evidence, затем выдаёт А адресную проверку нового exact integration SHA и закрытие обязательных gates. PASS2220 относится только к старому merge; объём повторных tests определяется изменённым поведением. Новые ветки допустимы только после итоговой успешной проверки А и coordinator acceptance.
