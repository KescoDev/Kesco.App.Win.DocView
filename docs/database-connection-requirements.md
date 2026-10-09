# Подключения к базам данных — обязательный контракт legacy

Прямое требование пользователя09.10.2026 17:23 МСК: **у каждой базы данных своя строка подключения; имена параметров строк подключения строго совпадают с legacy**. Это обязательное требование к новой реализации, конфигурации, тестовым примерам, preflight и поставке. Прежние stand shortcuts или указания сохранять существующий новый env contract не являются исключением.

## Подтверждённые имена

Источник: [legacy Program.SetConnectionString](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/cda8bc4eb27e7c72189ed40781b1d10cbebf1537/Kesco.App.Win.DocView/Program.cs), строки174–188, вызовы Lib.Win.Options.Root.OptionForced<string>; AppEnvironment/DocumentEnvironment — назначение потребителей.

| Назначение по legacy consumer | Точное имя параметра |
| --- | --- |
| ConnectionStringUser | `DS_user` |
| ConnectionStringDocument | `DS_doc` |
| ConnectionStringPersons | `DS_person` |
| ConnectionStringAccounting | `DS_buh` |

Это названия **параметров конфигурации**, а не переименование стандартных SQL connection-string keywords. Сохранять точное написание и регистр. Физические имена catalog/server не выводить из имён параметров; каждое значение задаётся самостоятельно. Четыре строки могут указывать на один SQL instance, но остаются четырьмя независимо заданными настройками. Не требовать, чтобы значения обязательно отличались.

Таблица подтверждает перечисленные legacy entrypoints, но не объявляет весь набор зависимых библиотек исчерпанным. Для любого дополнительного подключения сначала найти точное legacy имя и цепочку потребителей в pinned source/submodule, затем внести его в этот реестр. Наличие свойства ConnectionStringErrors само по себе не подтверждает имя параметра: не придумывать DS_errors/DS_fax/DS_master и другие ключи.

## Обязательные правила реализации

1. Каждая используемая база имеет собственное явно заданное полное connection-string value под соответствующим legacy ключом. Нельзя подставлять подключение документов для Users/Persons/Accounting или другой базы. Нельзя получать недостающую строку копированием другой и заменой Initial Catalog/Database, ChangeDatabase или догадкой по общему server.
2. Публичный конфигурационный контракт использует именно legacy ключи. Новые DOCVIEW_SQL_SERVER/AUTH/USER/PASSWORD и DOCVIEW_ACCOUNTING_SQL_SERVER/DATABASE не заменяют DS_user/DS_doc/DS_person/DS_buh и не считаются готовой production/domain конфигурацией. Старый stand helper допускается только как явно отделённый test adapter, который получает независимо заданные значения правильных ключей; отсутствие ключа не скрывать fallback.
3. Не выбирать localhost, фиксированный catalog или credentials по умолчанию в реальном/domain запуске. Отсутствующее/некорректное обязательное значение даёт понятную безопасную ошибку с именем ключа, без его значения. Необязательная интеграция может оставаться выключенной, если это предусмотрено её контрактом; нельзя молча направить её запросы в другую БД.
4. В DataAccess/configuration создать явное соответствие legacy key → database role → executor/factory → потребители. Передавать роли типизированно/явно, чтобы бухгалтерия/лица/пользователи/документы не получали один default executor по ошибке. WPF/Domain/Application не разбирают connection strings и не выбирают SQL каталоги.
5. Сохранить независимые server/catalog/auth/provider options каждой строки и исходные требования Application Name/workstation identity там, где они нужны legacy consumer. Не менять аутентификацию, trust/TLS или credentials другой базы ради доступности. Не выводить значения строк в UI/logs/receipt/Git; конфигурационные примеры — только placeholders.
6. Строки подключения **не меняют server-visible SQL patterns**: не переписывать исходные cross-database запросы/процедуры/трёхчастные имена без основания. Отдельные настройки не разрешают новую схему/процедуры/grants или перенос операций из одного legacy connection context в другой. Routing сверять с фактическим legacy caller.
7. Конфигурационные templates, environment adapters, preflight, publish receipt и runbook используют один реестр имён. Источник доставки параметров документировать; не предполагать, что пустой app.config legacy задаёт контракт — реальные имена читаются через Options.Root. Значения получать из разрешённого runtime configuration source; пользовательские/машинные настройки не переписывать автоматически.

## Приёмка

- Табличный тест точных имён всех подтверждённых ключей и маршрутизации каждого consumer, включая пользователей/язык, документы, лица, бухгалтерию.
- Независимые synthetic строки с различными server/catalog/auth/options: никакого влияния настройки одной базы на другую, никакого незаявленного обращения к серверу при unit test.
- Missing/empty/malformed и ошибочный ключ/алиас: безопасный отказ/явно disabled optional feature; никакого default DS_doc/localhost fallback.
- Проверка отсутствия утечки значений/credentials в ошибках, логах, preflight/manifest.
- Инвентаризация оставшихся providers и cross-database entrypoints с legacy source anchors. Наличие общей строки на прежнем стенде не подтверждает соответствие.
- Реальный domain smoke выполняется позже на разрешённых входах/правах; schema/column checks остаются OFF. Обновление этих правил само по себе не означает, что код уже исправлен.

## Исполнение агентами

**А** — владелец реестра конфигурационных ключей, parser/factory независимых подключений в DataAccess configuration, public config/template/preflight/deployment docs и их targeted tests. Это узкое расширение B19/B20 scope; legacy/source identifiers сверить, текущие stand-only defaults устранить из domain пути. Подготовить typed handoff для Б: роли/фабрики/интерфейсы и exact files/commit.

**Б** — владелец применения правильных подключений к B01–B18 consumers и shared Program/MainWindow composition по ownership24. Проверить existing и новые providers на использование правильной роли. Не дублировать конфигурационный parser А. Пока его exact контракт не опубликован, продолжать независимые исправления и подготовить явную таблицу требуемых подключений; не выдавать fallback за временно готовую интеграцию.

Не merge moving ref другого агента и не перезаписывать локальную работу. Coordinator объединяет exact handoffs. Каждый агент в следующем отчёте явно подтверждает ознакомление с DB-CONNECTIONS-LEGACY-01, перечисляет исправленные пути и открытые остатки. Основные задания продолжаются, новая общая блокировка стенда не вводится.
