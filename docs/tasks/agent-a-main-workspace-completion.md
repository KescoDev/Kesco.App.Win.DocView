# A-DEV-03 — завершить главное рабочее окно DocView

Ветка: `codex/agent-a-development`. A-DEV-02 принят как standalone development slice: [review](../audits/agent-a-existing-rendition-review-2026-10-06.md).
Это **один крупный этап** с конечным пользовательским результатом, не пять отдельных correction-задач. Не останавливаться после одного исправления ради нового назначения; закончить все независимые разрешённые части, затем единый handoff.

## Результат для пользователя
Пользователь выбирает документ в «В работе», каталоге или найденном; видит согласованные панели навигации/списка/документа/сообщений; пользуется компактными готовыми командами просмотра и меню; меняет размер/расположение панелей, закрывает/открывает окно и получает сохранённое состояние без clipping, зависания или потери выбора/черновика.
Новые функции и необходимый UI в этом scope делает А. Б работает только с готовыми metadata/dialog views.

## Рабочая база и точная передача
Координатор переносит из B HEAD `3d24fb9f1e56c2707dbb582a4b1ff80fd4068841` четыре MainWindow files и необходимый `Controls/LegacyParityVisuals.cs` точными Git blobs. [Манифест](shell-metadata-transfer-2026-10-06.json).
Не откатывать shell к прежнему A-виду и не merge/cherry-pick всю ветку Б. Helper неизменяемый для обоих. Б больше не меняет четыре shell files; остальной его код/PNG не переносится.
Сначала сохранить локальную работу, получить обновление своей ветки, проверить эти blobs/зависимость и обычную сборку. Это новая совместимая рабочая основа, ещё не independently tested merged application.
[Состояние проблем и evidence Б](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/corrections.md), [blockers](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/9d00a6470a7f5e92ef61c0bdb134639611c61c76/docs/ui-parity/functional-blockers-for-a.md).

## Связная реализация
1. **Геометрия и сохранение расположения.** Устранить S05: drag должен менять нужные панели, сохранять реальные fractions/heights/widths и восстанавливаться после reopen при messages0/1/2/hidden. Не считать любой DragCompleted доказательством результата. Проверить splitters дерева/списка и боковых/нижних сообщений в одной композиции. DIV-052: default maximized и 25/75 сохраняются, ручной профиль не сбрасывается.
2. **Размер и lifecycle окна.** Разобрать S04 по retained before/current evidence и исправить продуктовую причину, если она в приложении. Если причина UIA/driver — исправить конкретный механизм наблюдения/input с доказательством native bounds/state, без ослабления assertion и бесконечных retries. Normal→minimum→maximize→restore, закрытие и повторное открытие должны сохранять рабочую область. Нет отдельного полного test cycle на этот подпункт.
3. **Завершить панель просмотра.** S01: компактная legacy-композиция существующих image navigation/zoom/rotate/copy/edit actions, миниатюр, вариантов изображения и уже реализованных signature/conversation поверхностей. Сохранить tooltips, доступность keyboard, command predicates и UIA IDs; длинные надписи не должны съедать документ/переезжать случайными рядами. Использовать существующие assets; для новых нужных icons проверить permissive provenance. Не прятать действующие действия и не делать fake-кнопки. Недостающую клиентскую композицию реализованных capabilities закончить в этом этапе; функции за закрытыми gates не включать.
4. **Сообщения и общий toolbar/status.** S02/S03: сообщения читаемы в каждой поддерживаемой позиции; sender/date/body, paging/status доступны без необъяснённого clipping. Привести группы готовых menu/toolbar действий к legacy и единому источнику команды, сохранить cancel/busy/status. Не выдавать ещё не реализованные scan/print/export/native save за работающие. Для unavailable capabilities явно перечислить остаток; один такой gate не блокирует завершение остальных областей.
5. **Надёжная навигация и готовность команд.** Проследить F06: выбор папки/документа → актуальная selection → доступность SharedAccess/Properties → открытие/отмена → восстановление. Разобрать catalog cold-read/startup failure и Properties fixture guard read-only; исправлять доказанную клиентскую гонку/устаревшее состояние, не права/SQL guard под тест. Не менять reservations Б. Для Properties проверить menu и toolbar на одной существующей команде в доступном разрешённом stand; если guard объективно не допускает запуск, оставить конкретное BLOCKED и продолжить. Не менять production config/credentials или schema/reseed ради этого.
6. Зафиксировать функционально законченные области, оставшиеся gates и исходные legacy/DIV references. Это не задача на новый save engine, B14 activation или замену браузера.

## Границы
Разрешены MainWindow partials, Content, Messages, DocumentEditor/DocumentWindow composition, CommandIcons и непосредственно связанные portable workspace/content/message models/adapters/tests/tools для описанных проблем. Архитектурные и DB/server-visible patterns не менять. Никаких новых SQL writes/RPC, schema checks, migrations или массового redesign библиотек.
**42 view files Б по revision3 [whitelist](ui-parity-initial-whitelist.json) не менять**: в том числе свойства/права/связи. Публичные contracts их models/commands не менять без отдельного exact transfer; внутренние совместимые owner исправления разрешены. Helper LegacyParityVisuals не менять.
Существующий `tools/validation/ui-parity/**` принадлежит Б: изучать pinned evidence/source read-only. Свои новые/исправленные сценарии держать в `tools/validation/main-workspace/`; общие supervisor bounds не ослаблять.
Save/recovery A-DEV-02 остаётся принятой базой; исправлять там лишь обнаруженную regression от текущего этапа. Native/B14/browser/full-page-cache gates неизменны.

## Соразмерная проверка одного этапа
Сначала вся логика и UI. Внутри этапа — build и точечные regressions. Не писать тесты на каждую визуальную константу и не прогонять заново 2135/14 из A-DEV-02 без причины.
Затем один связный supervised GUI набор для Work/Catalog/Found, image controls, выбора/команд, messages placements, drag/persist/reopen и resize. Комбинации portable state проверять в targeted tests, не дублировать в GUI. Реальные viewed before/after, native geometry и finite owned exits обязательны для выводов о визуале.
Один full unfiltered SQL/save opt-in suite в конце всего этапа оправдан общей workspace-композицией. После узкого исправления — только затронутые проверки; полный повтор требует конкретного широкого риска. Docs-only handoff не требует повторного runtime.
Если стенд занят Б — продолжать код, не запускать конкурирующий GUI. Сохранить первые failures и не объявлять flakiness закрытой по зелёному retry.

## Публикация
Один `docs/audits/agent-a-main-workspace-handoff.md`: implementation/tested/report SHA, готовые пользовательские сценарии, статус S01–S05/F06 и stand guard, команды/результаты/ограничения, release desktop/fixture. Source-backed причины и доказательства исправления; runtime не смешивать с source assumptions.
`docs/ui-handoff/agent-a-ready-forms.md`: точные завершённые shell/content paths/states для последующей передачи Б, но не самостоятельное расширение его scope.
Обычный commit/push в свою ветку, сверить remote HEAD и ждать review. Не писать coordinator state/review. Скриншоты — evidence, не product assets и не содержимое будущей integration ветки.
