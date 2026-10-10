# C08-I1 — план подключения факсового справочника

Статус: **PLANNED**, не реализация и не runtime-приёмка. Выполнять отдельным
функциональным заданием после объединения exact пакетов08 и узкой merge-проверки.
Основание: [pinned handoff Б](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/docs/handoffs/agent-b-native-contracts-fax/integration.md).
Типы нового пакета Б сейчас в эту ветку не импортировались. Program не менялся.

1. Использовать уже созданные `RuntimeDatabaseRoles.Persons` / `Users` и общий
   diagnosed executor с исходными deadlines, UI admission и диагностикой ошибок.
   `Persons` — отложенная независимая роль DS_person; не разрешать её заранее ради
   запуска приложения. Ключи читаются независимо: HKCU SOFTWARE/Kesco, environment
   только при отсутствии того же ключа. Не подменять DS_person соединением DS_doc,
   не обращаться к DS_buh, не добавлять schema probe, SQL logger, запись контактов
   или дополнительный кэш. Значения соединений и контактные данные не логировать.
2. Создать `FaxRecipientService` с `SqlFaxRecipientReader` над borrowed DS_person.
   Отсутствующий/неверный ключ либо недоступность БД отключает только выбор контакта
   через существующую availability/diagnostic логику. Отложенный executor может
   отказать на первом чтении: этот исход тоже проверить; не считать non-null
   executor доказательством доступности. Save/mail и остальные возможности сохраняются.
3. `SqlFaxDialNumberResolver` optional, над DS_user и captured actor. Передавать
   точное имя legacy terminal client для RDP либо имя локального компьютера при
   локальном запуске. SQL wsid/IpAddress — другой контракт; не использовать wsid
   или RDP server hostname как доказанное имя клиента. В просмотренном текущем
   startup/DataAccess коде готового подтверждённого RDP client-name API не найдено:
   до отдельной реализации/проверки этого seam оставлять resolver null. В RDP
   ошибка получения client name не разрешает fallback на сервер. Международные
   `+digits` работают по исходному контракту без обращения к DS_user. Сохранять
   исходные VarChar/DbString параметры и server-visible запросы адаптера Б.
4. На UI-входе захватить actual operator/подтверждённый текущий язык. Передать
   `recipients` и `language` именованными optional аргументами в оба вызова
   `NativeFaxDesktop.CreateAsync` в Program: основной incoming/outgoing entry и
   callback `NativeExternalFolders`. Для отдельно используемого `FaxFeatureFactory`
   применять его additive overload с теми же captured сервисом/языком.
   Не захватывать меняющиеся row/filter/selection после создания запроса.
5. Оставить `sendPorts` null и `SqlLegacyFaxSender.enabled` false. Не включать
   telephony/native dialing, не подставлять simulator preparation/фиктивные права
   и не конструировать native archive source из fax-folder ID/имени файла.
   Новый справочник даёт только read-only выбор/проверку адресата.
6. Executors borrowed, lifetime у startup; native desktop/factory владеет своим
   DeliveryCoordinator, chooser — search/confirmation slots. Отмена возвращает
   null без отправки, закрытие отменяет и дожидается своих операций до освобождения
   parent services, поздние результаты не обновляют закрытые views. Unknown остаётся
   fenced/status-only: без source staging, auto retry/redial и повторной отправки.

Affected acceptance после разрешённого wiring: actual main → fax → recipient
для обоих entry paths; RU/EN/ET статические подписи с буквальными expected строками;
search → cancel, confirm, unavailable DS_person (включая ошибку deferred resolve),
missing DS_user, доказанный local/RDP client и failed client lookup; сохранение
Save/mail возможностей; close/drain с нулём собственных окон/процессов и нулём
внешних отправок. Controlled ports и synthetic fixtures; реальные endpoints,
устройства, домен, SQL2008R2 и новая публикация сохраняют прежние gates.

Связанный C08-I2 закрывается импортом общего UiTextCatalog сейчас; actual новые
окна Б требуют проверки после merge. C08-R1 exact copy capture остаётся отдельным
backend исправлением Б; существующая UI freeze/revision защита А сохранена.
