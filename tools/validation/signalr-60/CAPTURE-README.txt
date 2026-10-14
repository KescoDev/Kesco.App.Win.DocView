Для повторного сбора после дампа 12:11 используйте Capture-FirstFault.cmd.
Он сохраняет дамп в момент ACCESS_VIOLATION (C0000005), до уничтожения
ошибочного потока. Первый Enter — старт, второй — конец, интернет не нужен.
Для явного пути к ProcDump команда:

powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Capture-LegacyHost.ps1 -PackageDirectory . -ProcDumpPath "C:\Tools\procdump64.exe" -FirstChanceAccessViolation

Capture-SignalR.cmd сохраняет прежний режим: необработанная ошибка/завершение.
SignalR: сбор дампа LegacyBrowserHost

1. Скопируйте Capture-LegacyHost.ps1 и Capture-SignalR.cmd рядом с DocView.exe
   диагностической поставки dffb99ac. Используйте обычный PowerShell/cmd,
   не PowerShell ISE и не перенаправление ввода из файла.

2. Откройте PowerShell в этой папке и выполните:

powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Capture-LegacyHost.ps1 -PackageDirectory . -ProcDumpPath "C:\Tools\procdump64.exe"

   Замените C:\Tools\procdump64.exe фактическим путём к установленному ProcDump64.
   Интернет не требуется: скачивание и сетевые проверки сертификатов отсутствуют.
   Используется установленный ProcDump64; его SHA256 записывается в capture.json.
   При запуске ProcDump автоматически принимается лицензия Sysinternals.

   Альтернатива: запустите Capture-SignalR.cmd двойным щелчком.
   Скрипт ищет procdump64.exe рядом с собой и в PATH; если не находит,
   предложит ввести полный путь.

3. На приглашении Ready нажмите ENTER — начнётся захват.
   Дождитесь CAPTURING, откройте проблемную форму в DocView из этой же папки
   и воспроизведите исчезновение. Не переключайтесь между другими поставками.

4. Вернитесь в консоль сборщика и нажмите ENTER ещё раз — захват остановится,
   отладчик отсоединится, приложение останется работать.
   Дождитесь Finished. Второй Enter останавливает мониторинг, а не создаёт
   дополнительный дамп: дамп пишется при ошибке или завершении host.
   Автоматическое ограничение — 180 секунд, максимум 4 host, по одному дампу.
   При необходимости до запуска задайте -DurationSeconds 300 (максимум 5 минут).

5. Скопируйте всю папку logs\signalr-native-* вместе с обычными логами
   приложения в локальную error-logs. Нужны .dmp, а не только .txt.
   capture.json содержит StopReason: UserEnter либо TimeLimit.

При любом завершении host, включая штатное, может появиться дамп;
обычный лог нужен, чтобы отличить падение от закрытия. Скрипт собирает также
связанные ошибки журнала Windows. Он не отправляет данные, не устанавливает
системный отладчик, не меняет настройки браузера/реестра и не убивает DocView.
Дамп содержит память процесса, включая возможные данные формы и токены.
Храните его локально для анализа, не публикуйте в Git.

Документация и лицензия Microsoft:
https://learn.microsoft.com/en-us/sysinternals/downloads/procdump

