# A-DEV-01-C1 — сохранить доступ к незавершённой операции SavePart

Ветка: `codex/agent-a-development`. Проверенный handoff: `a1a5f0043b03c7a8836e9694fd032cbd9f1af435`; исходники последнего прогона: `f8024d7c4d2103b0f27f919dfbc5ec46816a23dd`.
**Текущее задание — исправления, не следующий функциональный этап.**
Основание: [review, ADEV-R1](../audits/agent-a-main-development-review-2026-10-06.md).
Сохраняются [ownership](development-ui-ownership.md) и [40 reserved files Б](ui-parity-initial-whitelist.json).

## 1. Зафиксировать проблему до исправления

На текущем коде проверить последовательность:
P = SavePart с неизвестным/частичным первым результатом → закрыть окно → Q = новое обычное сохранение → «Проверить сохранение» → переоткрыть runtime → вернуться к P.
Проследить реальные OperationId: сейчас LastSaveResult заменяется Q, Recover работает с Q, subsetResult удерживает P, но отдельного UI-пути к P нет.
Добавить детерминированную portable regression на этот межоперационный переход: fake должен реально возвращать разные результаты P/Q, а не бросать NotSupportedException для SaveLocal.
Проверить аналогичный путь SaveFax при доступном редакторе. Сохранить первый failed result/команду/точный SHA приватно; в handoff дать очищенное объяснение.

## 2. Исправить контракт владения и доступности

До правок уточнить feature assignment: какие незавершённые результаты удерживаются, как пользователь выбирает восстановление, когда разрешена следующая операция и когда снимается hold.
Рекомендуемый минимальный вариант для текущего standalone root: не допускать новую запись, которая вытесняет единственный незавершённый recovery handle, пока прежняя операция не получила подтверждённое терминальное состояние и её обязательное продолжение не имеет самостоятельного доступного владельца/пути.
Допустима вместо этого отдельная явно доступная recovery-команда для удержанного P при сохранении Q; тогда оба незавершённых результата должны оставаться доступны, состояния и предел удержания должны быть явными. Не создавать общий браузер журналов или новый recovery store ради этого исправления.

Обязательные инварианты:
- LastSaveResult как «последняя операция» не должен быть единственным владельцем незавершённой операции, если последующие операции разрешены.
- Unknown/partial P остаётся доступен для точного readonly recovery/существующего explicit completion после любых разрешённых действий, отмены, ошибки cleanup и same-process runtime reopen.
- Не подменять P на Q, не угадывать ID, не повторять Submit/файловую публикацию P и не открывать остаток только по положительным ID.
- Если применён admission gate, проверять его на уровне portable команды/взаимодействия, а не только серой кнопки. Отказ объяснить в status. Recovery, явная отмена/закрытие и поддерживаемое завершение не должны блокироваться вместе с новой записью.
- После подтверждённого разрешения P/остатка новые сохранения снова доступны. Cancel окна, временная ошибка и отсутствие proof не считаются разрешением.
- Сохранить отдельность первого и второго результатов, независимость копии, journal/stage/owner retention и cleanup retry.
- Проверить похожий риск для обычного незавершённого save/fax в этом же root; применять один узкий последовательный контракт, не добавлять второй save engine.
- При изменении поведения относительно legacy сначала записать source/решение/последствия/проверку в единый DIV; не выдавать это за новое отдельное решение пользователя.

## 3. Границы

Разрешены точечные изменения:
- `src/DocView.Presentation.Core/DocumentSave/DocumentSaveStandViewModel.cs`;
- `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveStandDesktop.cs`, `DocumentSaveStandDesktop.Subset.cs`, `DocumentSaveStandDesktop.Recovery.cs`, `DocumentSaveStandWindow.cs`;
- `tests/DocView.Tests/DocumentSaveSubsetDesktopTests.cs`; связанные existing DocumentSave stand/recovery tests только для конкретной регрессии;
- `tools/validation/subset-desktop/`;
- соответствующие feature assignment/validation, новый correction handoff, точечный progress/DIV при необходимости.

Сначала сохранить уже выполненную работу. Не менять 40 файлов Б, shared styles, MainWindow, Persistence/DataAccess/SQL, DocumentOutput, browser packaging или общие test supervisors. Не импортировать код Б. Если исправление доказанно требует другого пути — описать exact path/правку/причину координатору; не расширять scope самостоятельно.
BUI-F06 и startup/catalog flakiness остаются отдельными открытыми findings: не закрывать их успешным повтором и не начинать здесь спекулятивные исправления.

## 4. Проверки после исправления

1. Targeted regression: P Unknown/partial → попытка Q; подтвердить либо корректный отказ Q, либо доступность exact recovery обоих. Проверить SaveLocal и SaveFax, null/cancel результата Q, late result/cleanup failure, repeated click, reopen, завершение P и возврат доступности.
2. Real-worker/GUI local и существующий marked UNC: использовать First response-loss seam, пройти межоперационный переход, точный recovery/explicit completion и решение остатка. Проверять OperationId/identities, неизменность источника и число реальных публикаций. При gate Q не запускается; после разрешения P Q успешно сохраняется. При независимых handles обе операции восстанавливаются отдельно без replay.
3. Повторить существующую полную 14-case subset GUI matrix плюс новые regression-сценарии последовательно, с фактическим root exit/worker drain и независимым supervisor. Новые сценарии не заменяют старые.
4. Focused format/verify и Release build. Затем один полный unfiltered suite с прежними SQL/save opt-ins, без исключений/skip, schema/column check, import/reseed или ослабления проверок. Сверить discovery/TRX; 2095 — старая база, не навязанный итог после новых тестов.
5. Не смешивать успешные строки разных неуспешных матриц. Сохранять первые failures и отмечать необъяснённую нестабильность. Повтор нужен для доказательства исправления, не для сокрытия failures.
6. GUI/SQL общего стенда — последовательно с Б по опубликованному handoff. Проверить актуальную занятость; ранее освобождённый стенд не означает постоянную бронь. Не трогать чужие процессы.

## 5. Публикация и завершение

Новый отчёт: `docs/audits/agent-a-subset-recovery-retention-handoff.md`:
ADEV-R1 cause → fix → source paths → regression evidence; точные tested/implementation/report SHA; команды/counts/discovery; local/UNC GUI; сохранность source/fixture и освобождение стенда; открытые gates.
Обновить текущие feature validation/progress и основной handoff ссылкой на correction; прежние результаты и review не переписывать как будто дефекта не было.
Обычный commit/push только в свою ветку; проверить remote SHA, затем ждать review. START-HERE/state/review — координаторские файлы, не объявлять приёмку самостоятельно.
После исправления и независимой проверки будет выдан следующий связный этап основной разработки. До этого не начинать rendition/printed/deletion/B14/browser работу и не передавать новые формы Б.
