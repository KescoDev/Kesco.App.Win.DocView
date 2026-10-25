# A65 — actual Native save и boundary corpus, текущий отчёт

25.10.2026. **A65 ACTIVE; A66 приостановлен.** Product pin `35dab9e4` после `4a95726c`, `00d02f1b` и `52e74f99`. Validation helpers и компактные receipts сдаются вместе с этим отчётом; exact source SHA и команды указаны в receipts. Это сдача проверенного Native объёма на coordinator review, не объявление полной приёмки A65. GPT-6.1 Sol medium исполняет; Astra low только code review. Ветка `codex/docview-rewrite`, дистрибутив не публикуется.

Этот отчёт заменяет прежний simulator-only статус. Историческая сдача доступна в commit `0709fab0544d5fb525ad33e0f20fcd2668095b6b`; первоначальные ошибки и промежуточные запуски сохранены в [хронологии](r65-native-completion-progress.md). Предыдущие запреты native fixture/discovery и ожидание выбора replacement больше не действуют: пользователь разрешил выделенный стенд и вариант B.

## Стенд

SQL `OTR-AGENT-W-DEV`, Developer x64, база Документы, actor4 с отдельным marker `DOCVIEW-TEST-v1`. Все документы стенда помечены synthetic; перед каждым write проверяются actual instance/actor/archive/marker/count/identity и неизменные metadata/canonical hashes. Archive1: `C:\docView_migration\TestArchive\v1`. Scanner config: `C:\docView_migration\TestScan`.

OLE включён по разрешению пользователя; SQL max4096 MiB, xp_cmdshell0. Утверждённая пользователем правка только `C:\SCRIPTS\KescoDocs.wsc`: локальный WMI с impersonation3, exact before/after hashes. Registered COM TestImage под SQL identity Hr0. Без регистрации/restart/ACL/schema/procedure changes. См. [component receipt](native-component-receipt-2026-10-25.json).

## Native результаты

| Ветка | Фактический результат | Независимая проверка и предел |
| --- | --- | --- |
| Новый PDF из local dirty editor | Actual public ShowNewAsync/WPF → исходный SQL/master/COM → doc37318/image429, op233e7ca3; PDF3pages, только page2+90 | Fresh-process14 PASS и обычный Main/Ctrl+W reopen. Первый writer cleanup timeout сохранён как FAIL; save не повторялся. Исправленный fixture cleanup проверен последующими writer runs. Исходный пользовательский PDF incident OPEN. |
| Ordinary replacement | Actual Computer Use Main editor → Editor.Save, op3cf6daa5, image429; Completed required PropertiesAndPersons, editor clean | Fresh readonly14 PASS. Обнаружен Main thumbnail cancellation defect, исправлен в00d02f1b; позднее actual GUI regression ниже PASS. |
| Existing printed replacement | First printed430, replacement op6311bec8 →431/TIF2pages2536 | RPC был один; initial UNKNOWN из-за journal ImmutableArray equality. После исправления — readonly reconciliation и исходная required finalization через настоящий UI, затем отдельный verifier10 PASS, без image replay. Synthetic UDC callback; printer/spooler NOT_RUN. |
| Local editor → новое image existing doc | Actual public ShowNewAsync(existing37318)/ShowLocalEditor → image432, PDF3pages2677, op3fe2b296 | Writer10 PASS, separate fresh5 PASS; source/dirty graph preserved, explicit own-draft cleanup, exit0. |
| SavePart remainder | First op43099be4 →433 completed. Исправлен custom-name normalization отказ до второго RPC. Second op4ad4d200 заменил429 на исходные страницы1,3: PDF2pages1924, SHA1477…ADAB | Same-first readonly review13 PASS, continuation28 PASS ровно1secondRPC, fresh-process17 PASS без RPC;433/431/432/main/requisites сохранены. Продолжение восстановлено после выхода старого owner: live-original-owner UI acceptance отдельно OPEN. |
| TIFF из scanner directory → новый doc | Actual public local editor/NewDocument, doc37319/image434, op8ed6c5ea; TIFF3pages3994 | Writer16/fresh11 PASS. Guard actual scanner path SELECT; не scanner-tree click и не hardware scan. |
| RGB8 PNG → новый doc/TIF | doc37320/image435, op537286cb; TIFF1page872 | Writer14/fresh9 PASS, exact native pixels, source unchanged, cleanup/exit0. Другие PNG profiles этим не подтверждены. |
| Main + уже открытое Ctrl+W после замены | Actual Computer Use doc37319/image434, page2+90, op8b4ce5a0; TIF3pages3900 SHA363E…D787 | Оба окна загрузили3новых thumbnails без F5/переоткрытия, Ctrl+W сохранилоpage2, editor clean. Отдельный verifier11 PASS: native pixels page1q0/page2q2/page3q0. Menu.Exit, exit0, TimedOutfalse. |

Точные IDs/digests/ограничения: [remainder](r65-native-remainder-receipt.json), [raster](r65-native-raster-receipt.json), [Main/Ctrl+W](r65-native-main-ctrlw-receipt.json). Canonical429 и434 менялись последующими разрешёнными операциями; их прежние hashes — исторические receipts, повторный запуск старых verifier против нового файла недопустим.

## Corpus по дополнительному поручению пользователя

`C:\Dev\corpus`: перед запуском зафиксированы SHA256 всех11 документов и manifest. Small: все5валидных документов/12страниц Native read PASS; malformed8byte TIFF отклонён на source preparation, source unchanged, архив не затрагивался. Native save выбранной page2+90 и separate fresh reopen всех5 valid small файлов PASS: ровно5RPC, new images436–440, main429/все прежние metadata/canonical bytes сохранены. Save/fresh checks22/12,24/13,27/15,29/16,31/17; malformed11checks/0RPC. TIFF full-native normalizedRGBA8 exact, включая25.17Mpx6144×4096; битность/tags этим не подтверждены. Все исходныеSHA неизменны; parentpeak570MB. См. [small native receipt](r65-small-corpus-native-save-receipt.json).

Пользователь добавил `C:\Dev\corpus\Files`:85файлов,73TIFF/12PDF, включая Preview, test_pdf_stamps, tiff_problem. **Read-only Native import/annotations/bounded render:85 Loaded/575pages/0Refused**, без Warning/Error в журнале. Повторные SHA256 всех85 совпали. Это readability, не доказательство output fidelity, сохранности криптографической подписи PDF или исправления пользовательского TIFF edge. См. [receipt](r65-additional-corpus-readonly-receipt.json).

Пять больших root файлов проверяются адресно отдельными bounded Native процессами: metadata, sparse first/mid/last previews, подготовка одной страницы, cancellation/release. Full/soak/all-pages export не выполняется. Все5больших файлов: по21PASS, exit0/безtimeout, обе отмены реально наблюдались, private outputs/workers освобождены, исходники неизменны. На каждом подготовлена одна last-page; pixel fidelity этих5выходов не заявлена. Пиковый sampled working set117–343MiB, длительность2–11s. См. [large receipt](r65-large-corpus-receipt.json); soft memory cancellation не является hard cap.


Проверка выхода новых85файлов (selected last page+90, private same-format output, noSQL):23полных fidelity PASS,61отказ Native preparation,1недоступный independent oracle. Это отдельный результат от read-only85/575PASS. Предварительная точная классификация58TIFF-отказов:24 unknown YCbCr tags;23 недопустимых declared chunk ranges;4 zero-DPI/palette profiles;6 YCbCr sample profiles;1 JPEG-gray с неверным PhotometricRGB. Все3PDF отказа подтверждены реальным q1 diagnostic: AcroForm во всех3, signature fields в2, шифрование в1; public PdfDocumentOutputWriter.Source.Open strict gate. Для2одностраничных PDF неизменный q0whole-file passthrough реально прошёл; q1edit отказ не означает невозможность byte-identical copy. Для TIFF подтверждены representative actual stacks; вся61карта отдельно помечает actual и metadata-predicate evidence, [refusal map](r65-additional-corpus-refusal-map.json). Не все отказы являются дефектами продукта; display recovery не даёт право объявить повреждённые raster bytes lossless-output. Старый read-only probe не фиксировал HasMissingRasterBlocks; Loaded означает получение кадра, а не отсутствие повреждений исходных strip data.

Для case055 обнаружена настоящая недостающая writer-проверка: исходный Palette TIFF не содержит обязательного ColorMap, преобразованный private output также не открывается independent decoder. Исправлено в `35dab9e4`: выбранная rewrite-directory требует ColorMap SHORT с ровно3×2^bits entries и bits1..16. Native genuine RED8FAIL → finalNative15PASS (12new+3existing), Managed12PASS, Astra noP1/P2. Exactcase055 после правки SAFE_REFUSAL до результата/SQL/archive, sourceSHA unchanged и privateworkfiles0. Whole-file unchanged passthrough и preview recovery сохранены; палитра не выдумывается. Полный85прогон был до правки; после неё все5missing-palette cases дали wire Unsupported/TiffSamples без результата/SQL/RPC, positiveactualcontrol сохранил fullpixel PASS. Синтетические validpalette q90/subset также PASS. Полный85повторно не прогонялся. См. [fix receipt](r65-palette-fix-receipt.json), [postfix targets](r65-palette-postfix-receipt.json). Старые helper failures (redacted private path, borrow lifetime) сохранены как ошибки validation, не product fidelity failures.

Служебная очистка исторического прерванного case075 OPEN: recursive Remove-Item для exact owned work directory отклонён автоматической политикой с единственной причиной `blocked by policy`;2private working files оставлены, bypass/retry не выполнялся, исходники не затронуты.
## Изменения продукта и validation

- Включён явно non-atomic Native replacement трёх видов; AtomicReplacementAvailable=false. Fresh signatures/main/inventory перед dispatch, без blind retry. [ADR0007](../../adr/0007-document-save-protocol.md), [decision47](../../features/archive-replacement-47/decision.md).
- Local editor existing-document route подключён к существующему save engine; immutable ownership и preparation tickets, physical confirmation до clean/checkpoint, поздние dirty правки сохраняются.
- Transient editor-completion failure удерживает staging/CleanupPending для recovery, не повторяя save/finalization.
- Journal structural equality учитывает ordered prior printed image IDs после reload; остальные record fields проверяются строго.
- Shared thumbnail refresh заимствует существующий ready/pending RAM admission по exact context/image/generation; page/focus не создают source IO/SQL.
- Remainder review сохраняет UseCustomName для непустого current name. Два теста RED до правки, после целевой Native набор76 PASS; readonly actual отказ исчез, actual second save завершён.

Baseline Native113 и Managed113 PASS до последующих исправлений. После completion retention Native33 PASS/Managed11 PASS; journal backend29 PASS; shared thumbnail Native66 PASS; объединённый Managed95 PASS. Наборы пересекаются и не суммируются. Astra code review: блокирующие product замечания закрыты; simulator и unit PASS не подменяют Native evidence выше.

## Открытый остаток и следующий шаг

1. Corpus проверен: small5native/freshPASS, large5boundedPASS, Files85read/575pages и85privateoutputрезультатов,61refusal classification; missing-palette guard и5bad+1valid actualrechecks завершены. Это не реализация поддержки всех отказавших форматов.
2. Same-live-owner Native backend84PASS/fresh33PASS закрывает owner-restart gap. Actual SavePart UI-menu gate остаётся отдельно от public-owner/backend proof.
3. Исходный пользовательский PDF incident: нужны точные исходник/окно/команда/время/ошибка; успешный другой PDF его не закрывает.
4. Actual scanner-tree/external folder picker entry и visual legacy parity остаются отдельно от файла из configured directory.
5. Отдельные A64 gaps: physical DPI/wide, Escape drag, working legacy visual comparison, authorized EWS entry, невоспроизведённый TIFF black edge. Их не объявлять закрытыми по corpus readability.

Protected host не читался/не хешировался/не менялся. Native/cacheOFF/RAM lifetime/pageSQL0/centralSQL120 сохраняются; факсы paused, реальная почта/печать/сканирование и production writes не выполнялись. A66 сохранён и приостановлен. Таймер отключён на время работы; до простоя — самостоятельный fetch/check по действующим правилам, новый таймер не создавать.
