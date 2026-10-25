# А64 — продолжение по назначению 2631bcb7

25.10.2026, OTR-AGENT-W-DEV, ветка `codex/docview-rewrite`. Исполнители GPT-6.1 Sol medium; Astra low выполняет только review кода. Координация — основной исполнитель. Полная приёмка А64 остаётся OPEN; дистрибутив не публиковался.

Точный product/helper/test pin: `408b395e6f538c07850de0a3a20f912d76025c86`. База назначения — `2631bcb7abca6d8a948891eb4a8847c9ede91bca`. Единственная product-правка этого продолжения — условие клика в ImageOutputWindow; caller-copy и TIFF изменения относятся к проверкам.

## R64-C03: причина и исправление

До исправления `PreviewMouseLeftButtonUp` открывал редактор при любом `SelectedItem`, включая клик по пустому месту. Реальный CUA-клик воспроизвёл переход на вкладку редактирования. Квитанция `AttachmentClicks-Legacy-1-c03-before` — FAIL `C03:blank-area`, active count 0; это подтверждённый product failure.

Теперь на MouseDown запоминается identity строки под фактической точкой нажатия. MouseUp требует ту же строку под фактической точкой отпускания, то же выделение и доступность редактирования. Начало drag отменяет кандидат клика до `DoDragDrop`. Mouse capture не используется как доказательство нахождения курсора над строкой. Enter и Ctrl+Up/Down сохраняют PreviewKeyDown/Handled, стандартная обработка ListBox не выполняет действие повторно.

`AttachmentClicks-Legacy-1-c03-after` — **12 PASS**, Native, active count 0. Ввод — настоящие `sky.click/drag/press_key`, не вызов product handler. Восемь строк; проверены пустая область, реально появившаяся полоса прокрутки (стрелка, дорожка, thumb с изменением offset), drop вне списка, последующий обычный клик, полный порядок после перестановки, Ctrl+Down/Up и Enter. На каждом этапе проверены включение и соответствующие identity/вкладка/порядок. F8 лишь подтверждает завершённый жест и запускает assertions.

**Esc во время активного drag — OPEN.** API не предоставляет удержание кнопки мыши отдельно от Escape. Подготовлен отдельный explicit manual suite `AttachmentEscape`: он только наблюдает `QueryContinueDrag.EscapePressed`, не меняет Action и не вызывает обработчики продукта. Ручной запуск `AttachmentEscape-Legacy-1-c03-manual-escape` не получил F8 за 90 секунд, завершился FAIL/Timeout с active count 0. Это незавершённая ручная проверка, не product regression. Для закрытия требуется начать drag первой выбранной строки, удерживая кнопку нажать Esc, отпустить мышь и нажать F8; затем обычный клик по первой строке и снова F8. Сценарий не входит в unattended All.

## Несохранённая caller-copy

`CallerEntry-Legacy-1-actual-command-final-4` — **50 PASS**, Native/cacheOFF, active count 0. Открывается настоящий `DocumentEditorWindow`; кнопка поворота создаёт dirty выбранную страницу. Выполняется экземпляр защищённой команды меню полного редактора, затем production capture/preparation adapters открывают общую owned форму. Это actual WPF command с fixture composition, не физический CUA-клик и не production composition/защищённый host.

Managed compatibility: `CallerEntry-Legacy-1-actual-command-managed-Managed` — **50 PASS**, exit0, без supervisor timeout, active count0; тот же helper и четыре режима/ветви. Managed worker собран с 2 существующими package warnings, helper — с 0 ошибок / 410 существующими warnings. Native helper — 0 ошибок / 0 warnings. Независимый supervisor каждого прогона ограничен 180 секундами.

Disk и fake Email проверены отдельно на release и cancel. Caller90° плюс private copy90° дают точно проверенные lossless пиксели исходной страницы2 после 180°, а не только ожидаемый размер. Переход на второе output image и обратно сохраняет private правку. Отмена сохраняет revision/dirty state/поворот caller и исходный файл; audit/send отсутствуют. Перед успешным выпуском второй fixture исключается; выпускается одна настоящая архивная identity через штатный audit adapter. Fixtures используют `HasLayers=false`: отсутствие двойных архивных overlays этим новым сценарием не доказывается. Предыдущие архивные overlay-проверки сохраняют отдельный scope.

Первые CallerEntry попытки сохранены как неудачные: гонка выбора перед захватом и ошибочное предположение helper, что Items[0] — caller. Helper исправлен ожиданием и поиском исходной identity, product guards не ослаблены. Эти попытки не включены в 50 PASS.

## Окружение и оставшиеся gates

| Gate | Точный статус |
| --- | --- |
| C01/C02 | Прежние scoped PASS сохраняются; без конкретного дефекта не переписывались. Полный arbitrary HTML parity не заявляется. |
| Main/Ctrl+W/editor Disk | Ранее подтверждено открытие/закрытие; новый CallerEntry дополнительно проверяет fixture выпуск dirty редакции. Не приравнивать это к production writes. |
| Email main/Ctrl+W | BLOCKED: все шесть EWS ключей (`ENABLED`, `ENDPOINT`, `MAILBOX`, `SENT_FOLDER_ID`, `FOLDER_IDS`, `SENDERS`) отсутствуют в Process/User/Machine. Ящик, folder IDs и права не выдумывались; transport не включался. Нужен существующий авторизованный operator scope для проверки входа без отправки. |
| Физический DPI100/150 | BLOCKED текущим RDP. Пользователь разрешил временную смену и возврат200%; Settings → Система → Дисплей показал «Параметры дисплея невозможно изменить во время удаленного сеанса», scale controls disabled. DPI не менялся. Нужен отдельный/консольный либо заранее настроенный клиентом сеанс с подтверждённым WPF DPI1.0/1.5. LayoutTransform не засчитывается. |
| Wide/overflow | Прежний baseline267 PASS/тема при physical200% сохраняется. Требуемый scaled/physical wide gate не закрыт. |
| Legacy GUI comparison | Build восстановлен, startup FAIL до открытия форм; подробности ниже. Визуальное сравнение обоих режимов OPEN. |
| TIFF | OPEN: новые independent oracle tests12 Native/12 Managed PASS сужают гипотезы, но не воспроизводят инцидент и не являются fix. [Отдельный отчёт](../agent-a-tiff-edge-64-2026-10-22/report.md). |

Legacy собран из восстановленного source export cda8bc4e с закреплёнными библиотеками. Восстановлены штатные packages.config зависимости из nuget.org. Отсутствовавшие reference assemblies .NET3.5 получены как `Microsoft.NETFramework.ReferenceAssemblies.net35/1.0.3`; штатные targets подключены через `CustomAfterMicrosoftCommonTargets` только при построении. Framework targets исходников не менялись, Windows runtime/features не устанавливались, post-build publication отключена. .NET4.7.2 reference pack уже присутствовал. Сборка завершилась успешно, SHA256 полученного DocView.exe `9F50671222BE5E041D0E6336084C477DC8893B9B6793F9ABFB4B86F17EFA9803`.

Запуск через Computer Use не предоставил targetable window, процесс завершился. Windows Application event1026 в 10:13:56 МСК: `System.ArgumentException` в `System.Net.Mail.MailMessage..ctor` → `Kesco.Lib.Log.LogModule.SendMail` → `TaskMailSend.MailSend`. Источник показывает создание сообщения до создания SmtpClient, поэтому эта аварийная цепочка не дошла до SMTP send. Первичная ошибка, вызвавшая логгер, не установлена. Для повторной legacy попытки нужен безопасно настроенный legacy logging/startup context; почтовые настройки и исправления legacy не вносились. Наличие бинарника не объявляется работоспособным legacy. Локальные логи сборки/restore/runtime находятся в `C:\Dev\StandRecovery-2026-10-25\legacy-*.log` и `legacy-startup-runtime-error.txt`; сырые материалы не коммитятся.

## Проверка и остаток

Native Release helper после C03 собран с 0 ошибок / 0 предупреждений. Astra low не нашёл новых конкретных P1/P2 в просмотренных C03, CallerEntry и TIFF tests; это code review, не coordinator acceptance. Protected host не читался/не изменялся/не хешировался. Native/cacheOFF/SQL0+120/RAM lifetime и paused факсы сохранены. Production writes, реальные письма/печать/сканирование и Full/soak не выполнялись.

Воспроизводимые команды (уникальный evidence directory обязателен; manual suites требуют настоящего ввода):

```powershell
$env:PSModulePath='C:\Windows\System32\WindowsPowerShell\v1.0\Modules;C:\Program Files\WindowsPowerShell\Modules'
dotnet build tools/validation/unified-output-64/Probe/A64.OutputProbe.csproj -c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:NuGetAudit=false
# Для Managed отдельно построить Worker и Probe с -p:DocViewTiffBackend=Managed.
# Локальный supervisor, independent180s deadline:
& C:\Dev\StandRecovery-2026-10-25\Run-OutputProbe.ps1 -Suite AttachmentClicks -Run UNIQUE
& C:\Dev\StandRecovery-2026-10-25\Run-OutputProbe.ps1 -Suite CallerEntry -Run UNIQUE
& C:\Dev\StandRecovery-2026-10-25\Run-OutputProbe.ps1 -Suite CallerEntry -Run UNIQUE -Backend Managed
# Без локального launcher: A64.OutputProbe.exe <evidence-dir> <worker-exe> Legacy 1 <suite>;
# внешний supervisor должен ограничивать время и владеть только своим деревом процессов.
```

Далее: ручной Escape gate; сеансы physical100/150 и wide toolbar; безопасный работающий legacy startup для визуального сравнения; авторизованный EWS scope для входов без отправки; локальное same-generation воспроизведение TIFF по имеющейся диагностике. Пользовательский документ публиковать или передавать не требуется. При внешних блокерах сдаётся только подтверждённый независимый scope.
