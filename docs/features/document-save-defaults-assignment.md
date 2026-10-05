# B13 — шаблон и настройки save dialog

Source-based задание05.10.2026, до кода. Прочитаны полный TemplateClass,
AddDBDocDialog constructor (149–193), SetControlsState (364–374), success tail
(882–907), SettingsDALC.GetSettings/SetSaveSettings и original settings snapshot.

## Контракт

- Шаблон содержит только type ID/date/ordered persons. Это original process-local
  память, **не DB XML/template storage**. Новый owner создаётся composition root
  на lifetime приложения, без static global state. Publish immutable snapshot
  целиком; не смешивать поля разных одновременно завершившихся dialogs.
- Template применяют только к detached новому draft: name/number/description/
  protection не копируются из шаблона. Type defaults и person captions/current
  facts recheck остаются отдельными flows. Clear/remember выполняются после
  actual required save completion, не после review/temp creation/unknown response.
  Не обновлять по recovery journal без исходного запроса. Simulator completion
  не изменяет template owner native session.
- AddToWork, OpenSaved, SendMessage читаются через original sp_Настройки при
  открытии save dialog (это source GetSettings с effects, не ordinary Reload).
  Actor проверяется по unique SID до чтения. Nullable/missing settings не
  заменяются guessed production defaults.
- UI effective OpenSaved = AddToWork && stored OpenSaved. Message-required flow
  **или отключённый AddToWork** показывает checked/disabled SendMessage
  (SetControlsState/checkAddToWork_CheckedChanged); underlying optional preference не
  перезаписывается его forced value.
- Settings save использует original `UPDATE vwНастройки` для
  СохранениеДобавитьВРаботу/СохранениеОткрытьСохранённый и, **только когда выбор
  сообщения был доступен**, СохранениеПослатьСообщение. SID/current organization/
  остальные settings columns не пишутся. Нет outer client transaction/DDL/retry.
  Read-only actor preflight + original scoped-view UPDATE не являются atomic CAS.
  После statement допустимо наблюдать @@ROWCOUNT; это не дополнительный write.
- Сохранение choices — optional post-save step: его failure не превращает уже
  confirmed document в несохранённый и не запускает повтор file RPC. Cancellation/
  uncertain settings result требуют reload options, не rollback document.
- Application:1 active+16 waiting, finite30s including queue, caller-owned tasks,
  typed shared logging operation/outcome/timing, no PII/raw exceptions/Dispatcher.
  Все current options/forced message/template choices captured до accepted save.

## Stage acceptance после всей B13 logic/visual

### Type defaults — source-based дополнение до кода

Прочитаны DocTypeDALC field constants/GetDocTypes и DocumentEnvironment
GetDocTypeProperties/DoesDocTypeNameExist, AddDBDocDialog.buttonOK_Click477–486
и type selection1294–1301. Original type properties принадлежат ТипыДокументов.
НаличиеФормы==2 разрешает предложение CreateEForm, а СоздаватьЗащищеным=true
задаёт начальную protection при переходе из реквизитов к image/options review.
SQL bit maps to bool: исправление original byte mismatch записано DIV-124.
NULL protection не перезаписывает прежнее значение. NameExist>0 включает custom
name; отключение сохраняет raw input в detached draft, но UseCustomName=false
и normalized creation candidate не отправляют его в БД. UI не копирует number/date.

Reader запрашивает один current type по captured unique actor; не загружает весь
directory, не выполняет settings/SP/save/DDL. Source cached type table заменяется
current bounded read; это не authorization на создание EForm или native file save.
Application type service:1active+16waiting,30sincluding queue, captured input остаётся
неизменным, approved stage возвращает новый draft через явный ApplyForRequisitesReview.
Type/property lookup повторяется при изменении типа и перед обязательной review;
result/type mismatch, malformed/missing provider facts не становятся defaults.

Template apply/clear/remember после native completion, no update on partial/
unknown/simulator, concurrent immutable publication, no copied number/name/
description. Original settings effects, unrelated fields preserved, AddToWork
off→OpenSaved off, optional/forced message field omission, no rows/failure/cancel,
queue/deadline/redaction. GUI source-shaped checkboxes/template and повторное
открытие нового save dialog. Этот срез не завершает native save/finalization.
