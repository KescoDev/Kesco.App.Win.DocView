# А66 — диагностика legacy startup, 25.10.2026

Полноценный визуальный baseline legacy пока **BLOCKED**. Ниже диагностический запуск, а не обычная пользовательская приёмка. Legacy source/binaries/config не изменялись.

Использован отдельный x86 .NET Framework launcher в `C:\Dev\StandRecovery-2026-10-25\a66-legacy-diagnostic`: загружает существующий `DocView.exe` через reflection, регистрирует FirstChanceException и сохраняет только тип/HResult/stack. Хост отличается от штатного entry executable, поэтому его результат нельзя автоматически переносить на обычный процесс или использовать как визуальный эталон. Было два остановленных на первом исключении запуска и один запуск последовательности исключений. Последний owned PID 14932 завершился самостоятельно с диагностическим ExitCode=78, без deadline kill; живых diagnostic/DocView процессов после проверки не осталось.

Наблюдённая последовательность:

1. COMException `0x80004005` из `IWebBrowser2.Refresh` при установке AllowWebBrowserDrop/ScrollBarsEnabled в `DocControl.InitializeComponent` (строки 952/1004/1008). Приложение продолжило работу после этих исключений; они сами по себе не доказаны причиной завершения.
2. SqlException из `Receive.Connectfor`, `ExecuteReader`, строка 264. Точный SQL Number/сообщение текущий capture не сохранял; конкретная ошибка схемы/прав/trigger пока **не установлена**.
3. ArgumentException из `MailMessage..ctor` → `LogModule.SendMail` строка 776 → `TaskMailSend.MailSend`. Это вторичная ошибка логгера, скрывавшая исходный SQL отказ. Launcher остановился на этом исключении до SmtpClient/Send. До запуска проверено, что Email_support и SmtpServer пусты в обоих HKCU Registry32/64 представлениях; значения не менялись и не заполнялись.

## Важная граница эффектов

Source review после запуска установил: `Receive.Connectfor` выполняет **DELETE/INSERT** в `dbo.РегистрацияРассылки`, а не metadata-only SELECT. Поэтому этот диагностический запуск нельзя называть read-only проверкой. Успешное выполнение batch не подтверждено; SqlException также не доказывает отсутствие частичных эффектов. Повторные штатные запуски и cleanup через SQL не выполняются. Ошибка порядка диагностики учтена: перед дальнейшими form fixtures отдельно проверять constructor/OnLoad/background receiver paths.

Запуск использовал локальные стендовые connection settings, не production server. Это не запуск native archive save, не сканирование и не отправка письма; возможные notification-registration эффекты необходимо отличать от архивного сохранения. Журнал первичных исключений расположен в `a66-legacy-diagnostic/exception-sequence.txt`; console output оставлен локально и не публикуется.

Последующий **SELECT-only** metadata review: объект `Документы.dbo.РегистрацияРассылки` PRESENT; поля IPАдрес/Порт/Надёжность/КодУсловия/КодПараметра/КодПараметра2/Создано/Изменено существуют, defaults для timestamps присутствуют. Enabled triggers `tРегистрацияРассылки_Ins/Upd` существуют; insert trigger содержит ссылку на `Инвентаризация.dbo.Сотрудники` и отдельные операции с ДокументыИспользование. Наличие этих объектов не устанавливает конкретную причину SqlException и не является разрешением менять их.

Следующий безопасный путь: определить минимальный запуск настоящих отдельных legacy форм без Program.Main/фоновой регистрации и без save/discovery/mail эффектов. Все отличия такого fixture хоста документировать. Source-only Designer/resx passports и новая WPF реализация не заменяют действительный legacy runtime baseline; до его получения полная visual parity остаётся OPEN.

## Source-only повторная проверка 26.10.2026

Сохранённая последовательность выше не повторялась. Найденный существующий binary и безопасные constructor/Load границы трёх пилотов зафиксированы в [form-map.md](form-map.md); SHA и отсутствие исполнения — в [source-baseline-revalidation-2026-10-26.json](source-baseline-revalidation-2026-10-26.json). Восстановленный source неизменен по всем72 записям четырёх паспортов; это не доказательство source/binary equivalence.

Первичная наблюдённая ошибка — SQL в notification registration, вторичная — logger при построении MailMessage с пустыми настройками. Точный SQL Number/message отсутствует: нельзя заключать «не хватает таблицы», «нет прав» или «ошибка trigger». Новый capture должен писать SQL Number/HResult/stack локально до логгера, но **не** оправдывает повторный mutating Program.Main. Конструктор Email/Disk сам вызывает Show(), ArchiveSave уже обращается к настройкам и presave; безопасный form host пока только предложен, не исполнен. Почта не включалась, original source/binary/config не менялись, runtime baseline остаётся BLOCKED.