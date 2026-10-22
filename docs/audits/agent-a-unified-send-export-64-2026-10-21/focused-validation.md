# A64 — отдельная проверка почты, владельца копии и журналирования

22.10.2026. Native Release, последовательная сборка и целевой набор без GUI, production SQL и реальных писем. Проверка проведена на рабочем дереве A64 поверх `8ec93d23`, включая ещё не зафиксированную общую форму. Она не заменяет окончательную проверку формы и её выпуска после фиксации исходников.

## Результат

Сборка прошла; **37 тестов пройдены, 0 ошибок, 0 пропусков**, время исполнения тестов 924 мс. Проверены:

- подготовленные bytes/имена/HTML, подтверждённая отправка без вложений и реальные fake HTTP EWS-запросы;
- отрицательные проверки связи LocalOnly intent с фактическим происхождением вложений;
- неизвестный результат и проверка его состояния без повторной отправки, освобождение удержаний;
- чтение исходной функции внешних Email-контактов только по явному запросу, сохранение подчинённого лица, ручной ввод без SQL;
- private output owner с настоящей архивной identity без права архивного редактирования, запрет команд записи и повторного открытия источника;
- передача ограниченной диагностики TIFF в защищённый журнал;
- оба явно выбранных режима журнала: необезличенный и защищённый, с отдельной защищённой почтовой диагностикой.

Первый прогон дал 34/35. Единственный отказ — старый тест `CommonJournalDistinguishesHttpProtocolAndLostDispatchWithoutLeakingProviderContent("lost")`: он требовал защищённый файл, но создавал provider с текущим необезличенным режимом по умолчанию. В тесте явно задан `DisableAnonymization=false`; продуктовый режим по умолчанию не менялся. В повторный набор включены два существующих теста `SelectedModeReachesActualFileAndMailRemainsProtected`, чтобы проверить обе политики.

## Команда

```powershell
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -m:1 --disable-build-servers `
  -p:UseSharedCompilation=false -p:DocViewTiffBackend=Native `
  -p:DocViewSkipPublishedWorkers=true -p:WarningLevel=0 -p:NuGetAudit=false `
  --filter 'FullyQualifiedName~EwsMailboxClientTests|FullyQualifiedName~MailWorkflowTests|FullyQualifiedName~LocalOnlyMailIntentTests|FullyQualifiedName~MailRecipientDirectoryTests|FullyQualifiedName~OutputEditingOwnerTests|FullyQualifiedName~TiffDiagnosticForwardingTests|FullyQualifiedName~LoggingPolicy2026Tests.SelectedModeReachesActualFileAndMailRemainsProtected' `
  --results-directory C:\docView_migration\artifacts\a64-current\focused-tests `
  --logger 'trx;LogFileName=a64-native-focused-final.trx'
```

Локальные квитанции: `C:\docView_migration\artifacts\a64-current\focused-tests\a64-native-focused-final.trx` и `native-focused-final.log`. Первый отказ сохранён отдельно в `a64-native-focused.trx`; он не скрыт повторным прогоном. После завершения тестов слот сборки явно освобождён и передан исполнителю GUI-проверок. Full/soak и публикация поставки не выполнялись.

Окончательные product/helper pins и ограничения визуальной приёмки фиксируются в общем `report.md`. Данная проверка не закрывает исходный невоспроизведённый дефект чёрного края TIFF и A61.
