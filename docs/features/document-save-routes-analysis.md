# B13 — анализ маршрутов сохранения и удаления

Срез 04.10.2026. Дополнение к [заданию сохранения](document-save-assignment.md)
и [ADR 0007](../adr/0007-document-save-protocol.md). Это статический анализ
прочитанных исходников, не реализация, не выполнение production-процедур.
Legacy и импортированная схема не изменялись. Внешние master/native процедуры
нельзя подменять успешным стендовым adapter или пробным вызовом.

## Входы и принадлежность файлов

| Вход / проверенные источники | Действующее поведение | Контракт нового маршрута |
| --- | --- | --- |
| `DocControl.Save` → `SaveToArchiveComponent.Save/CallAbbDBDocDialog` | Изображение и архив обязательны; один pending AddDBDocDialog на исходный/временный filename. Повтор активирует окно. `RetrieveScanDate` берёт CreationTimeUtc | Владелец операции и immutable source identity, дедупликация по owned draft/source. Paths остаются в Infrastructure; await modeless review с конечной отменой |
| `DocControl.SaveNew`, `AddDBDocDialog.SetAndStartPresaveTask` | SaveAll: полный выбранный graph; SavePart: multiple либо current page, отдельная модель остатка; SaveSelected: фрагмент. SavePartDialog появляется по типу источника/selection | Captured stable page IDs/revision и native crop; preparation не меняет источник. Сохранение нового результата и дальнейшее действие с остатком — разные операции |
| `SaveScanerComponent`, `SaveFromScanerComponent`, `DocControl.CreateScanerComponent/CreateFromScanerComponent` | Captured scanner filename; описание/дата сканирования из ParseScanInfo либо creation time. После actual positive doc/image IDs файл удаляется, viewer очищается | Удаление только собственного acquisition lease после подтверждённых required save steps. User import не становится scanner-owned. Неизвестный исход сохраняет оригинал и recovery ownership |
| `SaveFaxInComponent.Save`, `SaveFaxOutComponent.Save` | Fax row существует и ещё без DocImageID. Sender/recipient defaults из контактов/папки; date из соответствующего FaxIn/FaxOut. Повторная FaxHasDocImage-проверка в AddDBDocDialog | Route port читает exact fax identity; повторная проверка перед dispatch и условная association после подтверждения. Привязка не выдаёт permission на повторный file save |
| `SaveFaxComponent.OnDocumentSaved`, `SaveFaxInComponent.CreateContactAfterFaxInSave` | CheckFax связывает fax/image; входящий факс без sender contact открывает внешний Web.ContactDialog и затем refresh event | Required association и optional contact follow-up имеют отдельные receipts. Production contact URL/серверный callback ещё не проверены; не выдумывать их протокол |
| `SavePartComponent.Save`, `SaveFromImageComponent.Save` | Первый override пуст; во втором AddDBDocDialog-вызов закомментирован. В изученных исходниках активные callers этих классов не найдены | Не переносить пустые классы как рабочую функцию. Реальная частичная операция выше живёт в DocControl.SaveNew; исторические handlers сами по себе не являются workflow |

В `SaveToArchiveComponent.Save` ветка modified fax создаёт имя временного файла
и сразу возвращается. Это обнаруженный незавершённый путь, а не подтверждённая
спецификация успешного сохранения. Его будущая замена должна получить DIV до кода.

## AddDBDoc и required / optional completion

Прочитаны constructor/defaults, preparation, `buttonOK_Click`, обработчик результата,
`SaveAfterAdd`; для page-subset также `DocControl.SaveNew` и его follow-up lambdas.

1. Dialog captures mode/source, scanner/fax flags, source date, chosen pages;
   template/settings задают type/date/persons/add-to-work/goto/message defaults.
2. Рабочий image готовится, plain raster преобразуется в TIFF; пользователь
   подтверждает correction dialog. Ошибка/отмена не создаёт DB save result.
3. Type/name/number/date/person/country/Similar review нужно переиспользовать
   из B11. Нулевой список лиц запрещён; один person (кроме паспорта) требует
   Yes. Проверки некоторых invalid-person/country prompts в legacy считают
   Cancel разрешением: это кандидат DIV, не правило безопасности для нового UI.
4. Новый файл копируется в archive Temp; procedure получает только basename.
   Move существующего изображения использует тот же procedure с пустым filename.
5. Positive actual doc/image IDs и bool wrapper precede SetDocPersons.
   Persons failure оставляет уже записанное content; это отдельная required
   finalization, не основание заново писать content. Legacy удаляет client temp
   раньше persons; новый owner удерживает recovery evidence по ADR.
6. Links, work, сообщения, открытие окна и EForm идут после результата, в разных
   handlers. Yes отличается от OK/Retry: `work = result != Yes`. Forced message
   cancel возвращает документ в Work. Не заменять эти result flags одним save bool.
7. Scanner cleanup и fax association вызываются DocumentSaved-event цепочкой.
   При partial completion их нельзя потерять или автоматически повторить file write.
8. SavePart сначала сохраняет новый документ, затем спрашивает о сохранении
   остатка старого изображения / отказе / открытии копии. Legacy остаток может
   заменять archive image либо исходный пользовательский файл; новый маршрут
   обязан использовать отдельный captured conditional action, не hidden mutation.

## SQL file-save boundary

Полностью прочитан экспорт `dbo.sp_ИзображенияДокументов_InsUpd` и relevant
`DocImageDALC` wrappers. Он допускает только `TIF`/`PDF`, положительный page count,
current SID employee, доступные документ/изображение, local archive, соответствующую
печатную форму. Existing EForm signatures newer than image block changes;
image signatures except DSP block physical rewrite. Это серверные ограничения,
не разрешение обходить более строгую текущую B12 editing authority.

- New metadata/image/archive membership создаются в transaction; printed-form
  replacement вызывает image-delete procedure; file save очищает virtual rotations.
- **COMMIT предшествует** `master.dbo.sp_CreateDocImage`. Затем обновляются
  actual bytes/date/pages, main image, replication и UDP notifications.
- File failure пытается удалить новые metadata rows и обнулить output IDs.
  Timeout/crash/потеря response не доказывают, что этот cleanup завершился.
- Move с пустым filename — отдельная DB transaction с переносом image/signature
  document IDs и main pointer, без file phase. Не использовать его для filename
  rename или подмены content; публичный перенос нельзя добавлять только потому,
  что wrapper существует.
- `DocImageInsert` получает scanDate, но не передаёт его SQL-параметром.
  Не добавлять новую колонку или обещать его сохранение в базе. Date semantics
  в neutral request и actual server receipt различаются.
- `DocImageFileUpdateExtError` распознаёт старые текстовые суффиксы ошибок;
  это не доказательство отсутствия effects и не основание для автоматического retry.
- `FaxDALC.CheckFax` делает отдельный INSERT в Факсы_ИзображенияДокументов;
  `FaxHasDocImage` читает её с NOLOCK. Это не atomic claim acquisition/file save.
  Required association нужно условно подтвердить с actual image/fax IDs; lost
  association response не разрешает повторное сохранение файла.

Production capability gate включает original master/native implementation,
local-archive/network resolution и подтверждение CAS для in-place replacement.
Их исходников нет в трёх schema snapshots. Никаких DDL или замены процедуры.
Exact-ID authorized read + physical fingerprint остаются обязательны;
таймштамп/размер/сходное название не устанавливают ownership неизвестного save.

## B13.02: установленные факты и недоступный контракт

- Полностью прочитан `dbo.sp_Delete_ИзображениеДокумента`: доступ по original view,
  запрет main nonprinted image, любой image signature, email/fax/save-disk/print
  history; архивирование metadata и DELETE в transaction, затем main/changed
  update. В этом body нет физического удаления файла: необходимо проверить
  зависимые adapters до объявления full delete receipt. Прочитанный
  `tАрхивыИзображений_ИзображенияДокументов_Del` удаляет replication rows;
  `tИзображенияДокументов_InsUpd` обновляет storage audit/current SID и сбрасывает
  virtual rotations при UPDATE. Эти bodies не выполняют filesystem deletion.
- Fax-history JOIN в этом экспорте сопоставляет fax code с image code. Не исправлять
  schema; будущий application/provider guard и DIV требуют отдельно проверить
  соответствующую association, чтобы не разрешить удаление отправленного image.
- `MergeDocsDialog` предлагает выбрать **удаляемый**, не surviving документ;
  первая radio выбрана по умолчанию. SimilarDocsDialog предпочитает единственный
  signed либо единственный EForm документ surviving. При двух conflicting forms/
  types показывается предупреждение; Cancel ошибочно не останавливает этот prompt.
- `PropertiesDBDocDialog.SaveDoc` сначала пишет допустимые properties/persons,
  затем вызывает `DocumentDALC.DeleteDoc(main, secondary, true)` и не проверяет bool.
  Ошибка merge не должна выглядеть успешным завершением нового диалога.
- General `DocumentRepository.DeleteDoc` подставляет main=-1 и кэширует до 51
  удалённых IDs; его нельзя использовать как merge adapter. Он не подтверждает
  наличие/отсутствие объекта после restart или partial effects.
- Actual merge/delete вызывает `master.dbo.sp_Delete_Документ` с deleted,
  replacement, execute flags. Implementation отсутствует в schema snapshots.
  Полный перенос linked financial data/rights/forms/messages/images и transaction
  boundary **не установлен**. Production merge/delete остаётся unavailable до
  достоверного source/server contract; не выполнять этот procedure «на пробу».

## Порядок реализации после закрытия B12

### Дополнение: полностью прочитанные зависимые triggers, 05.10.2026

- `tДокументы_InsUpd`: специальные номер/дата/type правила, ограничения
  signature/EForm/autonumber, stock/service date consistency, conditional
  bank-client unlink, server normalization, current-SID/UTC audit, access grants
  и UDP14. Canonical реквизиты получаются re-read, не вычисляются клиентом.
  Закомментированная синхронизация вагонов не является действующей side effect.
- `tДокументыДанные_InsUpd`: signed dependent invoice/basis, printed rendition
  и correcting-document guards, current SID audit; Money1 update типов
  2145/2078/2176 может изменить ровно один dependent form по полям791/1145.
  Browser callback не имеет права обходить эти server-owned правила.
- `tДокументыДанные_InsteadofDel` сначала затрагивает bank-client/MTR rows,
  затем запрещает printed/signature/basis deletion. Для form-only документа
  делает **ROLLBACK ambient transaction → BEGIN → master delete**. Это не
  generic DB-only atomic DELETE и не операция для finalization transaction.
  `tДокументыДанные_Del` дополнительно нормализует links/person positions и UDP14.
- `tИзображенияДокументовСтраницы_InsUpd`: visible image/current employee,
  page1..count, angle0/90/180/270, signature-or-later-form requirement; angle0
  удаляет stored row, audit/UDP15 остаются server-owned. Это virtual rotation,
  не физическая page mutation нового редактора.
- `tИзображенияДокументовНаОтправкуВПапках_InsUpd`: visible image/employee/folder,
  folder принадлежит получателю, current-SID audit. Folder selection не заменяет
  конечную проверку и не доказывает выпуск файла в destination.

Ни один trigger не изменён и не отключён. Source SQLService bypass не даёт
обычному desktop-процессу такой authority. Новые guards сохраняют исходную
процедуру и её неизвестные внешние effects; симулятор остаётся отдельным adapter.

1. Дополнить анализ dependent triggers, fax association и remaining save/Similar
   defaults. Зафиксировать каждый выбранный DIV в едином реестре до поведения.
2. Neutral immutable request/receipt/phase/ownership, current authorization и
   route facts; staged-file and durable journal contracts без PII и arbitrary paths.
3. Одна bounded async очередь accepted save/recovery; no automatic resend,
   fail-closed production capabilities, required finalization и optional follow-ups.
4. Separate explicit archive-file simulator с фазовыми faults, independent reopen,
   owned lease cleanup/restart; он не меняет legacy SQL или исходный archive.
5. Original SQL adapter через DataAccess, one nontransactional dispatch; recovery
   только exact known IDs. Метаданные/лица/links/fax finalization сохраняет исходные
   отдельные SQL операции и их границы; agent DIV не разрешает новую общую transaction.
6. Source-shaped AddDBDoc/SavePart/Similar/recovery visual и shared dirty guard.
7. После всей stage logic/visual — phase/race/SQL/fidelity tests, finite simulator
   GUI, profiling и debug; затем локальный коммит и следующий этап. Недоступные
   production master contracts остаются именованными ограничениями.
