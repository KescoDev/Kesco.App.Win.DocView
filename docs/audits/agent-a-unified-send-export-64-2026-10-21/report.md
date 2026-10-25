# A64 — работоспособный checkpoint по команде остановки

Актуальное продолжение на новом стенде: [отчёт 25.10.2026](followup-2026-10-25.md). Историческое состояние остановки ниже сохранено; оно не описывает текущую активную работу.

После нового назначения координатора: [C03 и оставшаяся приёмка](continuation-c03-2026-10-25.md).

22.10.2026. Пользователь потребовал остановить агентов, сохранить всю работу в интеграционной ветке, выполнить push и перечислить остаток. **Работа остановлена; A64 целиком не завершён и не принят.** Поставка не публиковалась.

## Состав checkpoint

Вся работа текущих исполнителей находится непосредственно в `codex/docview-rewrite`. Отдельных веток или worktree для этого исполнения не создавали; незабранных текущих commits субагентов нет. Новая общая форма, её adapters, private editing owner, Mail/Disk workspace и проверочные сценарии включены в этот checkpoint вместе с данным отчётом. Точный source/helper pin — commit, содержащий этот файл; его можно получить командой `git log -1 --format=%H -- docs/audits/agent-a-unified-send-export-64-2026-10-21/report.md`.

Уже входящие в историю результаты:

- `15c9496b`: последовательное размещение toolbar-групп и ограниченный overflow;
- `4c7c4e4a`, `7f5e4ae7`: ограниченная диагностика края TIFF и отдельный отчёт;
- `7497e37a`, `3af6073c`: Native output внешних штампов/аннулирования и явное владение пикселями при записи PDF;
- `68dd4628`: окончательные сведения о проверке Native overlays;
- `e026ee8c`: отдельные проверки почты/владельца/журнала и корректный явный защищённый режим старого теста.

## Что реализовано

Одна `ImageOutputWindow` и один `ImageOutputViewModel` обслуживают Email/Disk; прежние окна — тонкие adapters. Есть дерево, независимое включение изображений, сохранение имени/выбора страниц/рабочей копии при смене фокуса, редактор, режимные поля адресатов либо каталога. Подключены существующие реальные factories главного окна, Ctrl+W и редактора; их полная actual GUI проверка ещё впереди.

Private output owner сохраняет настоящую архивную identity и не выдаёт полномочий архивной записи. Выпуск использует прежние права, audit/intent, Unknown и lifetime-контракты. Совместимый просмотр допускает только расхождение DB size/pages с явным уведомлением; строгая проверка перед выпуском сохраняется. Добавлены захват исходных поворотов и DB layers, bounded binary IPC, их подготовка в Native TIFF/PDF, защита Replace выбранным immutable capture и исходным расположением. Эти новые интеграционные сценарии собраны, но ещё не все проверены end-to-end.

Полное сопоставление с исходниками legacy: [parity-map.md](parity-map.md). Реальный legacy startup остановился на модальном окне «Ошибка»; текст/причина не установлены, формы Email/Disk не открылись. Визуальное сравнение с работающими legacy формами не заявляется.

## Проверка работоспособности перед остановкой

После остановки исполнителей корневой агент проверил окончательное дерево, включая последние Apply/dialog lifetime изменения:

| Проверка | Результат | Локальная квитанция |
| --- | --- | --- |
| Native Release WPF build | PASS | `C:\docView_migration\artifacts\a64-current\stop-checkpoint\native-wpf-build.log` |
| Native Release expanded helper build | PASS | `stop-checkpoint\native-probe-build-final.log` |
| Целевые OutputPlan/Mail/Owner/Directory/TIFF diagnostics/logging-policy tests | **71/71 PASS, 0 пропусков**, 936 мс | `stop-checkpoint\stop-native-focused.trx`, `native-focused.log` |
| Actual WPF Local TIFF → Disk и fake/capture Email, текущий код | **30 проверок PASS**, ActiveCount=0 | `stop-checkpoint\local-gui-final\output64.json` |
| Native output captured overlays | **9/9 PASS**, затем **6/6 PASS** после PDF ownership fix | [native-overlays.md](native-overlays.md), [evidence](native-overlays-evidence.json) |

В actual Local GUI проверены физический поворот только выбранной страницы, сохранение имени/страниц/правок при смене изображения, включение/исключение, пакет параметров, неправильный каталог до Seal, один выпуск без повтора и закрытие после drain. Выпущенные TIFF содержат две страницы 96×64 и 64×96. Disk и захваченный Email attachment имеют одинаковый SHA-256 `544A1F4708B2FC9012DC636B5FD67587E2FFF2B47306AA9BD920B1A1BB4A35D1`; оригиналы не изменены. Это локальные synthetic файлы и fake transport, не production Email/SQL acceptance.

Первый финальный Local прогон вызвал захват пакетных настроек до готовности всех текущих проекций. Helper теперь ожидает `CanEdit` и совпадение актуальной ревизии каждого editor перед захватом immutable intent. Отказ сохранён в `stop-checkpoint\local-gui\output64.json`; успешный повтор — в отдельном `local-gui-final`. Продуктовую проверку ревизии не ослабляли. Полный UI-сценарий дочернего Apply dialog остаётся непроверенным.

Сборки выполнялись последовательно с `-c Release -m:1 --disable-build-servers -p:UseSharedCompilation=false -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:WarningLevel=0 -p:NuGetAudit=false`. Предупреждения подавлены указанным параметром; отсутствие ошибок сборки не означает отсутствие всех исторических предупреждений. Последний тестовый набор расширяет [предыдущий 37/37 прогон](focused-validation.md) классом `OutputPlanTests`.

## Что осталось

1. Запустить уже написанные expanded suites **Archive/Pdf/Large**. Пока они только компилируются. Нужны actual DB-overlay/stored rotation → оба транспорта, finished caller-copy без двойных слоёв, native PDF и 1000-страничный корпус, отмена/закрытие/SQL0.
2. Доказать смешанный разрешённый/отказанный набор: отказанные изображения видны, разрешённые выпускаются, отказанные не попадают в audit/transport. Source fix сделан после замечания review, окончательная end-to-end проверка не выполнена.
3. Проверить Replace: Prepare(A)/Seal(B) отказ, original-location exclusion, положительная перезапись, повторные свежие facts. Отдельно проверить compatible DB counts со строгим отказом выпуска, изменившиеся права/ревизию, возврат overlay budget после отказа и retry.
4. Довести визуальную parity: убрать добавленный ряд текстовых «Выше/Ниже» и вернуть legacy drag/drop порядка; сохранить высоту editor toolbar при refused/no-editor; проверить batch Apply dialog и его отмену/закрытие. Нужны строгие actual frame/видимая thumbnail readiness assertions.
5. Проверить все реальные входы main/Ctrl+W/editor, связанные документы, keyboard/focus, длинные имена/адресаты, ошибки/Unknown/partial failure и владельцев ресурсов при закрытии во время подготовки.
6. Повторить финальную toolbar geometry/overflow/font-metrics проверку после последней cache-condition правки; проверить общую форму Legacy/Light/Dark, resize, 100% и simulated150%. Физический DPI150% пока недоступен. Сделать дополнительную Managed compatibility проверку.
7. Обновить feature docs/DIV по окончательному поведению и передать **общий A64 source/evidence pin** на окончательный Astra/coordinator review. Scoped Native overlay review уже ACCEPTED без P1/P2; это не приёмка общей формы.

Отдельный исходный дефект чёрного края TIFF остаётся **OPEN**: исходник недоступен, причина не воспроизведена. Диагностика и независимые pixel checks готовы; [отчёт](../agent-a-tiff-edge-64-2026-10-22/report.md). Никакие крайние строки/столбцы не обрезались и не закрашивались. A61 gaps остаются отдельно OPEN.

## Остановка и сохранность

Все текущие исполнители и reviewer остановлены. Принадлежащие проверкам GUI/worker процессы завершены, слоты сборки и GUI явно освобождены. Никаких Full/soak, production writes, настоящих писем или публикации дистрибутива не выполнялось. Native/cacheOFF/SQL0+120 и fax pause сохранены. Protected host не редактировался; известный index blob — `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Пользовательские untracked `DocumentEditingHostService.cs`, `tools/validation/merge-only-09/` и два старых stash не включены в checkpoint и сохранены.
