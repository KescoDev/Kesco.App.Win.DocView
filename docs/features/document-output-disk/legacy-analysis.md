# B14.02: исходные цепочки вывода на диск

Исследование 05.10.2026, readonly checkout `C:/docView_migration/docView_old`,
baseline `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.
Пути ниже относительно legacy checkout. Это анализ исходников, не результат GUI
или production-проверки. B14.01 остаётся источником выбора страниц, имён и прав.

## Подтверждено исходниками

| Правило | Источник и наблюдение |
| --- | --- |
| Архивная выгрузка | `Kesco.Lib.Win.Document/Controls/DocControl.cs:1936`, `SaveToFile`: CanSendOut и отдельный CanDownload, DocumentsCollection, SendDocumentsFromArchiveDialog с SendType.Disk. |
| UI и параметры | `Kesco.Lib.Win.Document/Dialogs/SendDocumentsFromArchiveDialog.cs`, конструкторы и `SaveParametrizedImagesToSend/GetListOfParametrizedImagesToSendToSave`: Disk создаёт CreateDownloadControl; UseParametersToSave=false, добавление ImageToSendSaveParameters закомментировано. `SendDocumentsFromArchiveDialogExtensions.cs` содержит UI sizing/selection и HTML email drag/drop; отдельной disk publication-policy там нет. Прямой Download-fragment не подтверждён (B14.01). |
| Команда главного окна | `Kesco.App.Win.DocView/Forms/MainFormDialog.cs`, `SaveToDiskDocuments`, `SendDocumentsOut:7318`, `GetCurrentDocumentCollection:7278`: Disk передаёт текущую коллекцию в SendDocumentsFromArchiveDialog. Правила архивных/локальных прав и rejected selection исследованы в B14.01; повторного rights model нет. |
| SavePart/SaveSelected — другой сценарий | `Kesco.App.Win.DocView/Forms/MainFormDialog.cs:1494/1524`, `On_SavePart/On_SaveSelected` вызывают `DocControl.SaveNew`; `DocControl.cs:2019`, `SaveNew` открывает `SavePartDialog`, затем AddDBDocDialog. Это сохранение в архив с возможной последующей обработкой исходника, не основание менять collision-policy архивного Download. `Kesco.Lib.Win.Document/Dialogs/SavePartDialog.cs:40` строит копию модели выбора страниц. |
| Имена нескольких изображений | `Kesco.Lib.Win.Document/Components/DocumentModelItemToSend.cs`, `BuildFileToSendName`: автоматическое исправление имени через DocumentEnvironment, `_ImageIndex` для неосновного изображения, пользовательское непустое имя без исправления. `Kesco.Lib.Win.DocumentImageEditor/Models/ImageModel.cs:1344`, `GetExtension`: выбранный формат либо исходное расширение. B14.01 уже сохраняет точную конкатенацию. |
| Batch и один attachment | `Kesco.Lib.Win.Document/Controls/CreateDownloadControl.cs:452/488`, `StartDownload/MakeDownloadTask`: SortedImagesToSend, одна и та же функция для всех элементов, включая единственный; `DocumentImageEditorControl.cs:693`, `BatchProcessing(..., false, ...)`: последовательная обработка. |
| Коллизии Download | `CreateDownloadControl.cs:392`, `TryToDownloadFile`: overwriteFiles имеет private default false, активного переключателя не найдено. Пока File.Exists, выбирается `<base>_copy_1.<ext>`, затем 2 и т.д. Состояние каталога и гонки проверяются только платформой. Дубликаты логических имён в batch не запрещены. |
| Копирование локального оригинала | Там же: неизвестный формат, неизменённый или неконвертированный plain image идёт в `ImageModel.CopyFile(newFileName, false)`; `ImageModel.cs:803` непосредственно File.Copy, исключение даёт false. |
| Запись преобразованного/архивного файла | Там же: `ImageModel.cs:836`, `SaveFile` вызывает `Tools/ReadWriteDrawExtensions.cs:1269`, `WriteImageModelToFile`; `WriteFileBytesToFile:1252` открывает конечное имя FileMode.Create, FileShare.ReadWrite, пишет массив, Flush. Нет staging/replace, транзакции или rollback. |
| Ошибочная проверка успеха | TryToDownloadFile игнорирует bool CopyFile/SaveFile и возвращает File.Exists. Ошибка после создания/обрезания файла или существующий файл в гонке может дать ложный успех. Новый receipt требует подтверждения завершённой публикации, не Exists. Это кандидат для единственного DIV перед подключением. |
| Locked/access denied/disk full | CopyFile/SaveFile ловят Exception и дают false, внешний метод снова смотрит Exists. CheckPath/IsDirectoryWritable предварительно создаёт DeleteOnClose probe, что не гарантирует дальнейшую запись. Точный Win32-код/поведение сети не проверено; новая типизация ошибок принадлежит адаптеру. |
| Частичный успех | MakeDownloadTask добавляет failed items в undownloadedFiles и продолжает; нет удаления ранее сохранённых файлов. `FinishDownloadOperations:579` показывает отдельные списки; успех UI определяется только отсутствием undownloadedFiles. Исключения MakeDownloadTask подавлены и могут не попасть ни в один список. |
| Отмена | StartDownload блокирует повторный запуск downloadStarted/choosePathStarted, Freeze отключает controls. В MakeDownloadTask/CopyFile/SaveFile нет пользовательского CancellationToken. Закрытие/disposing редактора не доказывает безопасную отмену записи. |
| Отдельный редактор | `Kesco.Lib.Win.DocumentImageEditor/DocumentImageEditorControl.cs:4388/4428/4470`, CopyPlainImageSafeThread/CopyNotImageSafeThread/SaveImageSafeThread: при существующем имени MessageBox YesNo, Yes вызывает overwrite, No возвращает false. Это подтверждённая single-editor семантика, не предоставленная Download-policy replace/skip/cancel. |

## Audit: порядок и реальные write targets

`CreateDownloadControl.LogDownloadedFile:446` вызывает
`LogDownloadData.Log(DocID, ImageID, MachineName, path, reason)` **до** TryToDownloadFile
для каждого архивного изображения. Локальный файл не вызывает LogDownload.
`GetReasonToDownload:389` применяет Trim и PrepareTextParameter; path — каталог
после legacy GetPathToDownload (в т.ч. преобразование сетевого диска), не конечное
имя `_copy_N`. `MakeDownloadTask:503` получает identity, сохраняет LogId и SendType.Disk.
`Components/ImageToSendLogParameters.cs`, `BuildMark` использует положительный LogId,
ImageID и employee ID для метки архивного результата. Проверка вызывающей стороны
`logId < 0` пропускает ноль, но BuildMark требует > 0 — крайний случай для интеграции.

`Kesco.Lib.Win.Data/DALC/Documents/LogDownloadDALC.cs`, overload
`Log(int docID, int imageID, string compName, string path, string reason)` вставляет
только КодДокумента, КодИзображенияДокумента, СетевоеИмяКомпьютера, Путь,
ПричинаСохранения в logSaveDisk и получает SCOPE_IDENTITY. КодСотрудника и
ВремяСохранения **не** присваиваются этим клиентским путём. Их чтение и другой
overload Update не разрешают дополнительные column writes в новом Download.
Существующие серверные defaults/triggers необходимо сохранить; схема/колонки
не проверялись и не менялись. DB/audit port в B14.02 отсутствует.

Audit success + publish fail оставляет запись аудита без завершённого файла.
Audit failure (negative identity) блокирует публикацию; обратная последовательность
publish success + audit failure в этой цепочке не выполняется. Перенос аудита после
публикации создаёт новый server-visible workflow и не разрешён контрактом.
Receipt подтверждает только файл, не DB. Будущий владелец обязан получить реальные
doc/image ID, identity LogDownload, employee для метки, reason и destination,
затем предоставить законченный artifact с admission, привязанным к запросу.

## Платформа, кандидаты и неизвестное

Windows invalid/reserved names, регистр, trailing dot/space, длинные пути, UNC и
разрешения находятся в адаптере. Domain не исправляет OS-имена и не опрашивает диск.
Не найдено безопасной atomic publication в исследованной Download-цепочке;
временные файлы других archive/save цепочек не являются доказательством её наличия.
Нет обещания atomic batch, cross-volume move или filesystem+SQL transaction.

Безопасная staging publication, точные receipts вместо Exists, отмена и остановка
после неоднозначного сетевого commit требуют фиксации при интеграции в общий DIV;
здесь только интерфейсы и кандидаты, без изменения работающего поведения.
Конкретная неоднозначность: удалённый share выполнил финальный rename/commit,
но соединение оборвалось до подтверждения. Только такой эффект или нарушение
контракта publisher после входа в publication даёт Unknown; проверки пути и
подготовка без final publication имеют обычные failed/cancelled outcomes.
Повторное открытие/метки/байтовая fidelity, native memory и реальные ошибки ОС
не проверены в этом изолированном срезе.
