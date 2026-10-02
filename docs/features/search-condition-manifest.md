# B08 compiled-source metadata manifest

Baseline cda8bc4. The source csproj, not arbitrary directory contents, determines included types.

107 compiled contracts: 93 editor/selection contracts (90 leaves + 3 compounds), 6 generated containers, 7 FolderRules, 1 UnsupportedOption. Original category list: 76; incoming fax is restored under DIV-021. NegativeValueOption has no compiled consumer and is not a selection veto. SeparateOption relationships: 16.

| XML contract | Source class | Category/order | Main/index | SeparateWith | Negative | NegativeValue (unused) | Editor |
| --- | --- | --- | --- | --- | --- | --- | --- |
| EForm.Sing | EForm.Sign.Sign | -1/-1 | / |  |  |  |  |
| FolderRules.Document | FolderRules.Document | -1/-1 | / |  |  |  |  |
| FolderRules.DocumentType | FolderRules.DocumentType | -1/-1 | / |  |  |  |  |
| FolderRules.Incoming.MessageFrom | FolderRules.Incoming.MessageFrom | -1/-1 | / |  |  |  |  |
| FolderRules.MessageText | FolderRules.MessageText | -1/-1 | / |  |  |  |  |
| FolderRules.Outgoing.MessageIn | FolderRules.Outgoing.MessageIn | -1/-1 | / |  |  |  |  |
| FolderRules.Person | FolderRules.Person | -1/-1 | / |  |  |  |  |
| FolderRules.SignedBy | FolderRules.SignedBy | -1/-1 | / |  |  |  |  |
| Image.Image | Image.Image | -1/-1 | / |  |  |  |  |
| Image.NoSign | Image.NoSign.NoSign | -1/-1 | / |  |  |  |  |
| Image.NotSpreadOutHow | Image.NotSpreadOut.NotSpreadOutHow | -1/-1 | Image.NotSpreadOut/3 |  |  |  | SpreadOutHowSearchForm |
| Image.NotSpreadOutWhen | Image.NotSpreadOut.NotSpreadOutWhen | -1/-1 | Image.NotSpreadOut/2 |  |  |  | DateIntervalSearchForm |
| Image.NotSpreadOutWhere | Image.NotSpreadOut.NotSpreadOutWhere | -1/-1 | Image.NotSpreadOut/4 |  |  |  | TextSearchForm |
| Image.NotSpreadOutWho | Image.NotSpreadOut.NotSpreadOutWho | -1/-1 | Image.NotSpreadOut/1 |  |  |  | EmployeeListSearchForm |
| Image.Sign | Image.Sign.Sign | -1/-1 | / |  |  |  |  |
| Image.SpreadOutHow | Image.SpreadOut.SpreadOutHow | -1/-1 | Image.SpreadOut/3 |  |  |  | SpreadOutHowSearchForm |
| Image.SpreadOutWhen | Image.SpreadOut.SpreadOutWhen | -1/-1 | Image.SpreadOut/2 |  |  |  | DateIntervalSearchForm |
| Image.SpreadOutWhere | Image.SpreadOut.SpreadOutWhere | -1/-1 | Image.SpreadOut/4 |  |  |  | TextSearchForm |
| Image.SpreadOutWho | Image.SpreadOut.SpreadOutWho | -1/-1 | Image.SpreadOut/1 |  |  |  | EmployeeListSearchForm |
| Image.ИзмененоХранилище | Image.ИзмененоХранилище | -1/-1 | Image.Хранилище/2 |  |  |  | DateIntervalSearchForm |
| Image.ИзменилХранилище | Image.ИзменилХранилище | -1/-1 | Image.Хранилище/1 |  |  |  | EmployeeListSearchForm |
| Image.Получено | Image.Получено | -1/-1 | / |  | Не было получено по факсу |  |  |
| Message.FromTo.Date | Message.FromTo.FromTo_Date | -1/-1 | Message.FromTo/2 |  |  |  | DateIntervalSearchForm |
| Message.FromTo.Employees | Message.FromTo.FromTo_Employees | -1/-1 | Message.FromTo/1 |  |  |  | TwoEmployeesListsSearchForm |
| Message.Incoming | Message.Incoming.Incoming | -1/-1 | / |  |  |  |  |
| Message.Incoming.Chief | Message.Incoming.Incoming_Chief | -1/-1 | / |  |  |  |  |
| Message.Incoming.Employee | Message.Incoming.Incoming_Employee | -1/-1 | / |  |  |  |  |
| Message.Outgoing | Message.Outgoing.Outgoing | -1/-1 | / |  |  |  |  |
| UnsupportedOption | UnsupportedOption | -1/-1 | / |  |  |  |  |
| Выполнен | Document.Выполнен | -1/-1 | / |  | НеВыполнен |  | EmployeeListSearchForm |
| НеВыполнен | Document.НеВыполнен | -1/-1 | / |  | Выполнен |  |  |
| КодДокумента | Document.КодДокумента | 0/0 | / |  |  |  | КодДокументаSearchForm |
| СтрокаПоиска | Document.СтрокаПоиска | 0/1 | / |  |  |  | Text0SearchForm |
| ЛицаКонтрагенты | Document.ЛицаКонтрагенты | 0/2 | / |  |  |  | PersonListNewSearchForm |
| ТипДокумента | Document.ТипДокумента | 0/3 | / |  |  |  | ТипДокументаSearchForm |
| Название | Document.Название | 0/4 | / |  |  |  | TextSearchForm |
| Номер | Document.Номер | 0/5 | / |  |  |  | НомерSearchForm |
| Дата | Document.Дата | 0/6 | / |  |  |  | DateIntervalSearchForm |
| Описание | Document.Описание | 0/7 | / |  |  |  | TextListSearchForm |
| ВРаботе | Document.ВРаботе | 0/8 | / |  |  |  |  |
| Document.ChangedBy | Document.ChangedBy | 0/9 | / |  |  |  | EmployeeListSearchForm |
| Image.Изображение | Image.Изображение | 1/0 | / |  | ИзображениеОтсутствует, ОтсутствуетПечатнаяФорма |  |  |
| ИзображениеОтсутствует | Image.ИзображениеОтсутствует | 1/1 | / |  | Image.Изображение, ПечатнаяФорма, Image.NoSign.НеДСП |  |  |
| Image.Сохранил | Image.Сохранил | 1/2 | / |  |  |  | EmployeeListSearchForm |
| Image.ДатаАрхивирования | Image.ДатаАрхивирования | 1/3 | / |  |  |  | DateIntervalSearchForm |
| Image.ChangedBy | Image.ChangedBy | 1/4 | / |  |  |  | EmployeeListSearchForm |
| Image.ДатаИзменения | Image.ДатаИзменения | 1/5 | / |  |  |  | DateIntervalSearchForm |
| Image.Хранилище | Image.Хранилище | 1/6 | / |  |  |  | ХранилищеSearchForm |
| Image.НеВХранилище | Image.НеВХранилище | 1/7 | / |  |  |  | ХранилищеSearchForm |
| Image.SpreadOut | Image.SpreadOut.SpreadOut | 1/8 | / |  |  |  |  |
| Image.NotSpreadOut | Image.NotSpreadOut.NotSpreadOut | 1/9 | / |  |  |  |  |
| Image.РазмерИзображения | Image.РазмерИзображения | 1/10 | / |  |  |  | NumericIntervalSearchForm |
| Image.КоличествоСтраниц | Image.КоличествоСтраниц | 1/11 | / |  |  |  | NumericIntervalSearchForm |
| Image.ТипФайлаИзображения | Image.ТипФайлаИзображения | 1/12 | / |  |  |  | ТипФайлаИзображенияSearchForm |
| ЭлФорма | EForm.ЭлФорма | 2/0 | / |  | ЭлФормаОтсутствует |  |  |
| ЭлФормаОтсутствует | EForm.ЭлФормаОтсутствует | 2/1 | / |  | ЭлФорма, ПечатнаяФорма |  |  |
| СуммаДокумента | EForm.СуммаДокумента | 2/2 | / |  |  |  | NumericIntervalSearchForm |
| EForm.ChangedBy | EForm.ChangedBy | 2/3 | / |  |  |  | EmployeeListSearchForm |
| EForm.ChangedByMe | EForm.ChangedByMe | 2/4 | / |  |  |  |  |
| ПечатнаяФорма | EForm.ПечатнаяФорма | 2/5 | / |  | ИзображениеОтсутствует, ЭлФормаОтсутствует | ОтсутствуетПечатнаяФорма | ТипПечатнойФормыSearchForm |
| ОтсутствуетПечатнаяФорма | EForm.ОтсутствуетПечатнаяФорма | 2/6 | / |  | Image.Изображение | ПечатнаяФорма | ТипПечатнойФормыSearchForm |
| EForm.LinkedToByCurator | Contract.LinkedToByCurator | 2/7 | / |  |  |  | EmployeeListSearchForm |
| EForm.LinkedToByCuratorMe | Contract.LinkedToByCuratorMe | 2/8 | / |  |  |  |  |
| EForm.ДатаОплаты | EForm.ДатаОплаты | 2/9 | / |  |  |  | DateIntervalSearchForm |
| EForm.Sing.Выполнен | EForm.Sign.Выполнен | 2/10 | / | ЭлФорма |  | EForm.NoSing.НеВыполнен | EmployeeListSearchForm |
| EForm.Sing.ДатаВыполнения | EForm.Sign.ДатаВыполнения | 2/11 | / | ЭлФорма |  |  | DateIntervalSearchForm |
| EForm.NoSing.НеВыполнен | EForm.NoSign.НеВыполнен | 2/12 | / | ЭлФорма |  | EForm.Sing.Выполнен |  |
| EForm.Sing.Подписан | EForm.Sign.Подписан | 2/13 | / | ЭлФорма |  | EForm.NoSing.НеПодписан, EForm.NoSing.НеПодписанМной, EForm.NoSing.НеВыполнен | EmployeeListSearchForm |
| EForm.Sing.ПодписанМной | EForm.Sign.ПодписанМной | 2/14 | / | ЭлФорма | EForm.NoSing.НеПодписанМной | EForm.NoSing.НеПодписан, EForm.NoSing.НеВыполнен |  |
| EForm.Sing.ДатаПодписания | EForm.Sign.ДатаПодписания | 2/15 | / | ЭлФорма |  |  | DateIntervalSearchForm |
| EForm.NoSing.НеПодписан | EForm.NoSign.НеПодписан | 2/16 | / | ЭлФорма |  | EForm.Sing.Подписан, EForm.Sing.ПодписанМной, EForm.Sing.Выполнен | EmployeeListSearchForm |
| EForm.NoSing.НеПодписанМной | EForm.NoSign.НеПодписанМной | 2/17 | / | ЭлФорма | EForm.Sing.ПодписанМной | EForm.Sing.Подписан, EForm.Sing.Выполнен |  |
| Message.Incoming.By | Message.Incoming.Incoming_By | 3/0 | / |  |  |  | EmployeeListSearchForm |
| Message.Incoming.Read | Message.Incoming.Incoming_Read | 3/1 | / |  | Message.Incoming.Unread |  |  |
| Message.Incoming.Unread | Message.Incoming.Incoming_Unread | 3/2 | / |  | Message.Incoming.Read |  |  |
| Message.Incoming.Date | Message.Incoming.Incoming_Date | 3/3 | / |  |  |  | DateIntervalSearchForm |
| Message.Incoming.Text | Message.Incoming.Incoming_Text | 3/4 | / |  |  |  | TextSearchForm |
| Message.Outgoing.By | Message.Outgoing.Outgoing_By | 3/5 | / |  |  |  | EmployeeListSearchForm |
| Message.Outgoing.Date | Message.Outgoing.Outgoing_Date | 3/6 | / |  |  |  | DateIntervalSearchForm |
| Message.Outgoing.Text | Message.Outgoing.Outgoing_Text | 3/7 | / |  |  |  | TextSearchForm |
| Message.FromTo | Message.FromTo.FromTo | 3/8 | / |  |  |  |  |
| Transaction.Has | Transaction.Финоперации | 4/0 | / |  | Transaction.Hasnot |  |  |
| Transaction.Hasnot | Transaction.ФиноперацииОтсутствуют | 4/1 | / |  | Transaction.Has |  |  |
| Transaction.ДатаФиноперации | Transaction.ДатаФиноперации | 4/2 | / |  |  |  | DateIntervalSearchForm |
| Transaction.ТипФиноперации | Transaction.ТипФиноперации | 4/3 | / |  |  |  | ТипыФиноперацийSearchForm |
| Transaction.Основание | Transaction.ФиноперацияОснование | 4/4 | / |  |  |  |  |
| Transaction.Подтверждение | Transaction.ФиноперацияПодтверждение | 4/5 | / |  |  |  |  |
| Image.Sing.Подписан | Image.Sign.Подписан | 5/0 | / | Image.Изображение |  | Image.NoSing.НеПодписан, Image.NoSing.НеПодписанМной | EmployeeListSearchForm |
| Image.Sing.ПодписанМной | Image.Sign.ПодписанМной | 5/1 | / | Image.Изображение | Image.NoSing.НеПодписанМной | Image.NoSing.НеПодписан |  |
| Image.Sing.ДатаПодписания | Image.Sign.ДатаПодписания | 5/2 | / | Image.Изображение |  |  | DateIntervalSearchForm |
| Image.NoSing.НеПодписан | Image.NoSign.НеПодписан | 5/3 | / | Image.Изображение |  | Image.Sing.Подписан, Image.Sing.ПодписанМной | EmployeeListSearchForm |
| Image.NoSing.НеПодписанМной | Image.NoSign.НеПодписанМной | 5/4 | / | Image.Изображение | Image.Sing.ПодписанМной | Image.Sing.Подписан |  |
| Image.Sing.Аннулировано | Image.Sign.Аннулировано | 5/5 | / | Image.Изображение | Image.NoSing.НеАннулирован |  | EmployeeListSearchForm |
| Image.Sing.ДатаАннулирования | Image.Sign.ДатаАннулирования | 5/6 | / | Image.Изображение |  |  | DateIntervalSearchForm |
| Image.NoSing.НеАннулирован | Image.NoSign.НеАннулирован | 5/7 | / | Image.Изображение | Image.Sing.Аннулировано |  |  |
| Image.Sing.ИмеетШтампы | Image.Sign.ИмеетШтампы | 5/8 | / |  |  |  |  |
| Image.NoSing.НеИмеетШтампов | Image.NoSign.НеИмеетШтампов | 5/9 | / |  |  | Image.Sing.ИмеетШтампы, Image.Sing.Подписан |  |
| Image.Sing.УстановленДСП | Image.Sign.УстановленДСП | 5/10 | / |  | Image.NoSign.НеДСП |  | EmployeeListSearchForm |
| Image.NoSign.НеДСП | Image.NoSign.НеДСП | 5/11 | / |  | Image.Sing.УстановленДСП, ИзображениеОтсутствует |  |  |
| СвязанСДокументом | Links.СвязанСДокументом | 6/0 | / |  |  |  | LinkedDokumentSearchForm |
| ТипОснования | Links.ТипОснования | 6/1 | / |  |  |  | ТипДокументаSearchForm |
| НетТипаОснования | Links.НетТипаОснования | 6/2 | / |  |  |  | ТипДокументаSearchForm |
| ТипВытекающего | Links.ТипВытекающего | 6/3 | / |  |  |  | ТипДокументаSearchForm |
| НетТипаВытекающего | Links.НетТипаВытекающего | 6/4 | / |  |  |  | ТипДокументаSearchForm |
| 1C.Проведен | _1C.Проведен | 7/0 | / |  |  |  | БухгалтерииSearchForm |
| 1C.НеПроведен | _1C.НеПроведен | 7/1 | / |  |  |  | БухгалтерииSearchForm |
| Бухгалтерский | _1C.Бухгалтерский | 7/2 | / |  |  |  |  |

Category -1 means the original source checkbox list omits this contract. Empty Editor means EditNode opens no child; MyOption/current-employee activation is handled separately. The generated container and FolderRules contracts are not selectable in the new search UI. Original index numbers remain in this audit table; runtime incoming-fax insertion shifts the subsequent image list positions only.

Source FromTo_Date/FromTo_Employees has no Meta.Description resource: the portable summary uses explicit field captions, while its parent keeps the source caption. Source EForm.LinkedToByCurator names differ from the obsolete Curator switch labels; no nonexistent source child is claimed.
