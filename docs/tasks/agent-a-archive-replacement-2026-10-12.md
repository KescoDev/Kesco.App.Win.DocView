# A-ARCHIVE-REPLACEMENT-47 — замена существующего архивного изображения

Рабочая ветка **codex/agent-a-archive-replacement-2026-10-12**. [Общий план/ownership](archive-replacement-image-fidelity-plan-2026-10-12.md) обязателен. Прочитать AGENTS.md и профильные правила тестирования/архитектуры. Начальная product версия **d39c8cd35c4390089772b71376e85e2453d15c8a**. Не повторять revision46 console/merge validation.

## Цель и измеримый результат

Довести три пользовательских пути: (1) сохранить редактирование поверх выбранного существующего изображения, (2) заменить прежнюю печатную форму по исходной legacy-семантике, (3) после выделения страниц сохранить остаток вместо исходника отдельным явно подтверждённым шагом. Сохранить new document/new rendition/copy, native retention, journal/recovery и права.

Это задание на реализацию и проверку, не только новый аудит. Но разрешение реализовать функцию **не разрешает молча ослабить действующий ADR0007**, выдумать серверную атомарность, изменить DB pattern или включить опасный путь одной заменой Unsupported→true.

## A1. Краткая сверка источников и решение

Прочитать актуальный ADR0007, native save repository/boundary, SqlArchiveImageProcedure, DocumentSaveRemainders*, NativeDocumentSaveDesktop.Remainders/Recovery, retained completion и последние non-fax R2 reports. Общий migration CSV устарел: native merge/delete и missing-group completion уже реализованы, их не переписывать.

Сопоставить исходные SaveAfterAdd/DocImageFileUpdate/printed replacement с реально установленными оригинальными sp_ИзображенияДокументов_InsUpd, master sp_CreateDocImage/sp_CopyDocImage и file helpers. Использовать уже сохранённый source inventory docs/audits/agent-b-native-contracts-fax-2026-10-10/source/ как read-only источник без запуска факсов. Не считать Mode0 безопасной dry-run операцией. Наличие процедуры и предварительный reread не доказывают CAS.

В docs/features/archive-replacement-47/decision.md дать для каждого из трёх путей: original inputs/IDs, права/подписи, порядок SQL и файлов, commit points, rollback/partial effects, concurrent legacy writer window, доступные доказательства результата, неизвестные части. Отделить гарантии исходной системы от требований нового клиента.

Рассмотреть практически выполнимые варианты: подтверждённая исходными механизмами условная замена; явно описанная legacy-совместимая замена с её реальными ограничениями; отдельное сохранение нового изображения как выбор пользователя. Третий вариант уже существует и не считается выполнением replace. Предложить конкретный рекомендуемый вариант, а не снова общий список рисков.

Если исходный механизм удовлетворяет действующему ADR — документировать и реализовать без нового ожидания. Если необходим отказ от уже установленной гарантии ADR/изменение DB contract или исходники не позволяют обосновать replacement, сохранить refusal именно этого пути и дать координатору готовое решение с точными последствиями и планируемыми изменениями. Не называть такой путь завершённым. Пока решение требуется, закончить независимые contracts/UI review/remainder wiring/recovery и проверки отказов, не останавливать всю работу. Делегирование DIV позволяет обычные implementation choices, но не обход явного запрета SQL/schema/protected source.

## A2. Реализация разрешённого пути

- Immutable capture actual document/image/printed-form/source revision/graph/pages/actor до async ожиданий; fresh rights/signatures/revision перед отправкой. Смена документа/выделения/версии не подставляет другой объект.
- Один явный review: что заменяется, какие страницы/форма, что остаётся и какие последствия подтверждаются. Сохранить legacy guards; без новой универсальной системы разрешений.
- Подготовка TIFF/PDF в owned worker, bounded streaming и исходная геометрия/аннотации. Использовать existing writer, не переписывать imaging backend/quality policy.
- Journal intent до effects; исходные отдельные SQL/file/finalization boundaries, без outer transaction, новых column writes или автоматического retry.
- После dispatch timeout/cancel/lost response — Unknown при неопределённости, не NotStarted. Старый source/draft/owned remainder и точные IDs сохраняются до обоснованного disposition. Нельзя повторить запись, удалять старое изображение или признать новый файл успешным только по size/date/похожему ID.
- Recovery различает подтверждённый успех, доказанный отказ до effects, partial и unknown. Повторные нажатия/IPC/restart не создают повторного dispatch. Не потерять исходную причину отказа.
- UI остаётся responsive; cancel/close имеет владельца и конечный drain. Реальные рабочие команды main/child/inline, где соответствующий путь предусмотрен, должны вызывать одну реализацию. Не менять protected host.

## A3. Печатная форма и остаток

Печатная форма: установить точное множество старых изображений и исходный порядок create/update/delete; последующая ошибка не отменяет уже подтверждённый предыдущий шаг. Не выдавать копию нового rendition за замену старого. Подписи/права/изменившийся состав формы проверяются по исходному контракту.

Остаток: первая операция выделенных страниц должна быть точно подтверждена; потом независимый review второй операции с новым identity и сохранённой связью с первой. Native owner/DPAPI/journal retention уже есть — расширить его, не писать второй журнал. Проверить закрытие и restart между шагами, отмену второй операции, Unknown второй операции и явное безопасное удаление только своего остатка. Не включать native replacement через SimulatorDocumentContext и не переносить simulator CAS как доказательство SQL гарантий.

## A4. Проверки после логики/визуала

Focused сборки и существующие regressions по мере работы; затем meaningful проверки:
- три пути × успех/denied/signed/stale/concurrent change/cancel before dispatch/partial after commit/lost acknowledgement/restart;
- отдельный конкурентный writer после client reread; доказать заявленную гарантию либо сохранить наблюдаемый конфликт/ограничение, не скрывать race под тестовым lock;
- file failure/sharing/ACL/журнал недоступен, old file/draft retention, no duplicate dispatch, идентичность actual target;
- первая операция split успешна, вторая отказала/неизвестна; подтверждённая первая не повторяется;
- unchanged new document/new rendition/copy/missing-group recovery;
- собственный конечный actual WPF proof для review/confirm/cancel/dirty/close/перезапуска и физических подготовленных TIFF/PDF, отдельно от simulator-only статуса.

Запись/замена только в документированном disposable fixture своего задания на выделенном стенде по существующим разрешениям. До mutation записать ownership, исходные hashes/IDs и допустимый cleanup. Существующие119/37315/чужие документы не заменять. При отсутствии разрешённого disposable native fixture выполнить доступные controlled проверки, native gate назвать отдельно; не создавать grants/DDL и не обходить права. Не отправлять почту/печать/факс.

## Границы файлов и сдача

Разрешены необходимые product roots Domain/DocumentSave, Application/DocumentSave, Infrastructure/DocumentSave, Persistence.SqlServer/DocumentSave, Presentation.Core/DocumentSave, Presentation.Wpf/DocumentSave и точечная save composition в Program/MainWindow/DocumentWindow/DocumentEditor. Новые файлы по feature grouping; существующие shared contracts менять минимально. Fax partials/неотносящиеся mutation workflows не менять. tests/DocView.Tests — только связанные save/remainder regressions. Свои дополнительные proof scripts — tools/validation/archive-replacement-47. Imaging/console/general UI polish вне scope; находки передать отдельно.

Итог docs/audits/agent-a-archive-replacement-2026-10-12/report.md и report.json: exact source/tree/build hashes; по каждому из трёх путей реализовано/фактический native proof/controlled only/decision required; исходный SQL contract; changed files; tests/outcomes; первоначальные failures; own cleanup; точный оставшийся blocker. Обновить ADR0007/единый DIV по реально принятому решению, не помечать неподтверждённое решение как одобрение пользователя. Большие sensitive artifacts вне Git, safe hashes/commands в отчёте.

Не затягивать сдачу ради чужого Б или отсутствующего production окружения. Обычный push только своей ветки, никакого merge. Не считать три отказа с новым UI завершённой replacement feature.
