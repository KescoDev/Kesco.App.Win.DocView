# Матрица редактора поиска B08

Снимок 01.10.2026. Строки получены из SearchCriterionCatalog и исполнения
независимых samples SearchCriteriaEditorTests; это проверка покрытия, а не
доказательство production parity. SQL-проверка каждого имени —
ExtendedSearchSqlStandTests; два hierarchy-условия проверены как явно недоступные
на стенде без исходных inventory views. Правила симулятора находятся в
SimulatedFoundSearchStore и соответствующих Simulated* facts; поля создает
FoundSearchWindow.CriteriaEditor только для выбранного условия.
Legacy-контракт имен сверяется с SearchOptionsHandler/SearchOptionsDialog.

| Legacy/editor name | Typed criterion | SQL compiler | Editor attributes |
| --- | --- | --- | --- |
| `СтрокаПоиска` | `FreeSearchCriterion` | FreeSearchSql | `value` |
| `КодДокумента` | `DocumentIdsCriterion` | SqlFoundSearchStore | `value`, `mode` |
| `Название` | `DocumentTextCriterion` | DocumentTextSearchSql | `value` |
| `Номер` | `DocumentTextCriterion` | DocumentTextSearchSql | `value`, `position` |
| `Описание` | `DocumentDescriptionCriterion` | DescriptionSearchSql | `value`, `mode` |
| `Дата` | `DocumentDateCriterion` | SqlFoundSearchStore | `min`, `max` |
| `ВРаботе` | `DocumentWorkCriterion` | SqlFoundSearchStore | `value` |
| `Document.ChangedBy` | `RecordedEditorCriterion` | FormAndFinancialSearchSql | `value`, `mode` |
| `Выполнен` | `DocumentCompletionCriterion` | DocumentCompletionSearchSql | `value`, `mode` |
| `НеВыполнен` | `DocumentCompletionCriterion` | DocumentCompletionSearchSql |  |
| `ТипДокумента` | `DocumentTypeCriterion` | DocumentTypeSearchSql | `value` |
| `ТипОснования` | `LinkedDocumentTypeCriterion` | DocumentLinkSearchSql | `value` |
| `НетТипаОснования` | `LinkedDocumentTypeCriterion` | DocumentLinkSearchSql | `value` |
| `ТипВытекающего` | `LinkedDocumentTypeCriterion` | DocumentLinkSearchSql | `value` |
| `НетТипаВытекающего` | `LinkedDocumentTypeCriterion` | DocumentLinkSearchSql | `value` |
| `СвязанСДокументом` | `DocumentRelationCriterion` | DocumentLinkSearchSql | `ID`, `Osnovaniya`, `OsnovaniyaAll`, `Vytekayuschie`, `VytekayuschieAll` |
| `ЛицаКонтрагенты` | `PersonSearchCriterion` | PersonSearchSql | `value`, `mode`, `PersonOrganization`, `PersonPhysical`, `PersonBank`, `PersonCheck`, `PersonUncheck`, `PersonArea`, `PersonOPForma`, `PersonUsers`, `PersonThemes`, `PersonSubThemes`, `PersonAnyBusinessProject`, `PersonBusinessProject`, `PersonSubBusinessProject`, `PersonNullBusinessProject` |
| `ЭлФорма` | `DocumentContentCriterion` | SqlFoundSearchStore |  |
| `ЭлФормаОтсутствует` | `DocumentContentCriterion` | SqlFoundSearchStore |  |
| `Image.Изображение` | `DocumentContentCriterion` | SqlFoundSearchStore |  |
| `ИзображениеОтсутствует` | `DocumentContentCriterion` | SqlFoundSearchStore |  |
| `Image.Получено` | `IncomingFaxCriterion` | SqlFoundSearchStore |  |
| `Бухгалтерский` | `AccountingDocumentCriterion` | FormAndFinancialSearchSql |  |
| `Transaction.Has` | `FinancialOperationCriterion` | FormAndFinancialSearchSql |  |
| `Transaction.Hasnot` | `FinancialOperationCriterion` | FormAndFinancialSearchSql |  |
| `Transaction.Основание` | `FinancialOperationCriterion` | FormAndFinancialSearchSql |  |
| `Transaction.Подтверждение` | `FinancialOperationCriterion` | FormAndFinancialSearchSql |  |
| `ПечатнаяФорма` | `PrintedFormCriterion` | PrintedFormSearchSql | `value`, `mode` |
| `ОтсутствуетПечатнаяФорма` | `PrintedFormCriterion` | PrintedFormSearchSql | `value`, `mode` |
| `СуммаДокумента` | `FormAmountCriterion` | FormAndFinancialSearchSql | `min`, `max` |
| `Image.РазмерИзображения` | `ImageRangeCriterion` | ImageMetadataSearchSql | `min`, `max` |
| `Image.КоличествоСтраниц` | `ImageRangeCriterion` | ImageMetadataSearchSql | `min`, `max` |
| `Image.Хранилище` | `ImageStorageCriterion` | ImageStorageSearchSql | `value`, `subnodes` |
| `Image.НеВХранилище` | `ImageStorageCriterion` | ImageStorageSearchSql | `value`, `subnodes` |
| `Image.ТипФайлаИзображения` | `ImageFormatCriterion` | ImageMetadataSearchSql | `value` |
| `Image.Сохранил` | `ImageActorCriterion` | ImageMetadataSearchSql | `value`, `mode` |
| `Image.ChangedBy` | `ImageActorCriterion` | ImageMetadataSearchSql | `value`, `mode` |
| `Image.ИзменилХранилище` | `ImageActorCriterion` | ImageMetadataSearchSql | `value`, `mode` |
| `EForm.ChangedBy` | `RecordedEditorCriterion` | FormAndFinancialSearchSql | `value`, `mode` |
| `EForm.LinkedToByCurator` | `ContractCuratorCriterion` | FormAndFinancialSearchSql | `value`, `mode` |
| `EForm.ChangedByMe` | `RecordedEditorCriterion` | FormAndFinancialSearchSql | `value`, `mode` |
| `EForm.LinkedToByCuratorMe` | `ContractCuratorCriterion` | FormAndFinancialSearchSql | `value`, `mode` |
| `Image.ДатаАрхивирования` | `ImageDateCriterion` | ImageMetadataSearchSql | `min`, `max` |
| `Image.ДатаИзменения` | `ImageDateCriterion` | ImageMetadataSearchSql | `min`, `max` |
| `Image.ИзмененоХранилище` | `ImageDateCriterion` | ImageMetadataSearchSql | `min`, `max` |
| `EForm.ДатаОплаты` | `PaymentDateCriterion` | FormAndFinancialSearchSql | `min`, `max` |
| `Transaction.ДатаФиноперации` | `FinancialOperationCriterion` | FormAndFinancialSearchSql | `min`, `max` |
| `1C.Проведен` | `AccountingPostingCriterion` | FormAndFinancialSearchSql | `value` |
| `1C.НеПроведен` | `AccountingPostingCriterion` | FormAndFinancialSearchSql | `value` |
| `Transaction.ТипФиноперации` | `FinancialOperationCriterion` | FormAndFinancialSearchSql | `value` |
| `Image.Sing.Подписан` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `Image.NoSing.НеПодписан` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `Image.Sing.ПодписанМной` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `Image.NoSing.НеПодписанМной` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `Image.Sing.ДатаПодписания` | `SignatureSearchCriterion` | SignatureSearchSql | `min`, `max`, `Separate` |
| `EForm.Sing.Подписан` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `EForm.NoSing.НеПодписан` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `EForm.Sing.ПодписанМной` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `EForm.NoSing.НеПодписанМной` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `EForm.Sing.ДатаПодписания` | `SignatureSearchCriterion` | SignatureSearchSql | `min`, `max`, `Separate` |
| `Image.Sing.Аннулировано` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode`, `Separate` |
| `Image.Sing.ДатаАннулирования` | `SignatureSearchCriterion` | SignatureSearchSql | `min`, `max`, `Separate` |
| `Image.NoSing.НеАннулирован` | `SignatureSearchCriterion` | SignatureSearchSql | `Separate` |
| `Image.Sing.ИмеетШтампы` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode` |
| `Image.NoSing.НеИмеетШтампов` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode` |
| `Image.Sing.УстановленДСП` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode` |
| `Image.NoSign.НеДСП` | `SignatureSearchCriterion` | SignatureSearchSql |  |
| `EForm.Sing.Выполнен` | `SignatureSearchCriterion` | SignatureSearchSql | `value`, `mode` |
| `EForm.Sing.ДатаВыполнения` | `SignatureSearchCriterion` | SignatureSearchSql | `min`, `max` |
| `EForm.NoSing.НеВыполнен` | `SignatureSearchCriterion` | SignatureSearchSql |  |
| `Image.SpreadOutHow` | `ImageDistributionCriterion` | DistributionSearchSql | `value` |
| `Image.SpreadOutWho` | `ImageDistributionCriterion` | DistributionSearchSql | `value`, `mode` |
| `Image.SpreadOutWhen` | `ImageDistributionCriterion` | DistributionSearchSql | `min`, `max` |
| `Image.SpreadOutWhere` | `ImageDistributionCriterion` | DistributionSearchSql | `value`, `mode` |
| `Image.NotSpreadOutHow` | `ImageDistributionCriterion` | DistributionSearchSql | `value` |
| `Image.NotSpreadOutWho` | `ImageDistributionCriterion` | DistributionSearchSql | `value`, `mode` |
| `Image.NotSpreadOutWhen` | `ImageDistributionCriterion` | DistributionSearchSql | `min`, `max` |
| `Image.NotSpreadOutWhere` | `ImageDistributionCriterion` | DistributionSearchSql | `value`, `mode` |
| `Message.Incoming.By` | `MessageSearchCriterion` | MessageSearchSql | `value`, `mode` |
| `Message.Incoming.Date` | `MessageSearchCriterion` | MessageSearchSql | `min`, `max` |
| `Message.Incoming.Text` | `MessageSearchCriterion` | MessageSearchSql | `value`, `mode` |
| `Message.Outgoing.By` | `MessageSearchCriterion` | MessageSearchSql | `value`, `mode` |
| `Message.Outgoing.Date` | `MessageSearchCriterion` | MessageSearchSql | `min`, `max` |
| `Message.Outgoing.Text` | `MessageSearchCriterion` | MessageSearchSql | `value`, `mode` |
| `Message.Incoming.Read` | `MessageSearchCriterion` | MessageSearchSql |  |
| `Message.Incoming.Unread` | `MessageSearchCriterion` | MessageSearchSql |  |
| `Message.Incoming.Chief` | `MessageSearchCriterion` | MessageSearchSql | `value`, `mode` |
| `Message.Incoming.Employee` | `MessageSearchCriterion` | MessageSearchSql | `value`, `mode` |
| `Message.FromTo.Employees` | `MessageSearchCriterion` | MessageSearchSql | `value`, `value2` |
| `Message.FromTo.Date` | `MessageSearchCriterion` | MessageSearchSql | `min`, `max` |

Всего: 90 пользовательских имен. Aliases legacy
исправляются LegacySearchXmlAdapter; generated groups и FolderRules сюда не входят.
Same-row, отрицания, поврежденные исторические данные и DIV проверяются отдельными
truth tables и SQL fixtures; общий smoke не заменяет их.
