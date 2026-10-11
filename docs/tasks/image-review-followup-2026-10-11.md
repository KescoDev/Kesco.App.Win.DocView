# Revision43 — корректировка промежуточной работы, 11.10.2026

Поручение пользователя 12:38 МСК: проверить промежуточные отчёты и скорректировать работу. Это следующее назначение после остановки А для coordinator review; продолжить по уточнённым заданиям. Исторический PAUSED_BY_USER в checkpoint сохраняется как факт прошлого, ожидание именно этих корректировок закрыто. Внешние процессы координатор не запускал.

Проверено по опубликованным исходникам/diffs/отчётам, Windows runtime координатор не повторял:
- А HEAD b56bb161cd7ddd6ba5197144752062f7d03450a8, quality product d71ff00c117a81ad6712e41a6dfba8a0a36c8b87.
- Б HEAD 0bce208893977970e7919b7a465e8f47d7518545.
- Frozen correction product 8ddc8aa09a3b87a355f65acb995b1d7df30431ee / tree 4d8e3d180ad6918e867795586703248431570fb4, handoff А 54ea74b7573c39a4e3fd9f3bb3cab57951eb71d2.
Merge НЕ разрешён. Revision41/42 и ownership сохраняются, этот документ уточняет приоритет и доказательства.

## Вывод проверки

| Область | Подтверждено | Не закрыто / решение |
| --- | --- | --- |
| Editor details и area TIFF | Реализация есть; Managed actual-WPF/worker, TIFF source-reference и отдельные session tests в отчёте | Main preview отсутствует; latest-source dual-backend final matrix и независимая PDF/detail GUI проверка нужны |
| Worker reuse | Код переиспользует ProcessPageRenderer для unmodified All; source/native document закрывается после каждого запроса | Это process reuse, не retained-document cache. 9→1 процессов и разовые времена не статистическое сравнение |
| Закрытие detail | Новый detailSlot есть в DocumentEditorViewModel.Detail.cs | В DocumentEditorViewModel.CloseAsync нет detailSlot.DisposeAsync, хотя render/thumbnail/projection slots наблюдаются. Исправить ownership gap; утечка/зависание runtime этим просмотром не доказаны |
| Print | А воспроизвёл Unavailable/PrinterSelection/Unconfigured; А и Б показали положительный chooser/cancel с существующей Microsoft Print to PDF | Не классифицировать задним числом все старые отказы; никакой physical submission |
| GUI profiler | Б исправил отсутствующий ID-search control, path/acceptance, owned-window handling; positive temporary export/reopen pilot | Новейший runner ещё без полного успешного маршрута |
| Шесть revision41 попыток | В обеих сериях 0/3 comparable full routes; все receipts failed/incomplete, owned cleanup 87/87 и54/54 в handoff | Нельзя публиковать среднее как backend comparison. Сначала focused pilot |
| Input | Б отменил своё утверждение о topmost WindowsTerminal: измеренный WS_EX_TOPMOST=false | Не выдавать защитное временное поднятие своего HWND за доказанную причину; собрать phase/hit/capture/DPI evidence |
| Quality toolkit | 162 worker observations, 18 tiny fixtures, 54 группы ×3; 54 exact matches baseline | Это старый bilinear baseline; не проверка area quality А и не три whole-GUI runs. Own GUI overlap исключает performance выводы |
| Источники отчётов | revision41 пакеты уже есть и проверены Б | WAITING_PINNED_PACKAGES_REVISION41 в старых report/progress устарел. Current status должен однозначно ссылаться на актуальный handoff |
| Heavy SQL docs | А видит backing files/rows, но текущему principal нет соответствующих строк в vwДокументы | Не менять grants/views/rows и не маскировать simulated authority под archive GUI acceptance |

Новые корректировки:
1. А: закрытие detail/session, рабочая детализация main preview, окончательный контракт displayed publication и final paired quality packages.
2. Б: стабилизировать один focused physical-input pilot, развести state correctness и cleanup, обновить current evidence index, независимо проверить новые pixels/geometry после package А.
3. Не тратить новые полные серии на известную ошибку установки ввода или незавершённый runner. Сначала минимальный reproducer, correction и pilot.
4. Не расширять задачи общими рефакторингами, exhaustive method instrumentation или открытием source native document на всю сессию. Последнее не требуется без отдельного measured need.

## Пакеты и зависимости

Revision41 уже доступна:
- Managed C:/docView_migration/publish/DocView-Corrections02-Final-Managed-20261011-105649.
  Manifest SHA B8A43C59B7C251E8C4B7EB8659FB27036DA6A5BFCF718E5C9EB246391A6DA73C.
  Worker SHA 5E3B51CCDB08B920461EE7A0E3E62243D3B41B0A10016CA1035414320BA4EA6A.
- Native C:/docView_migration/publish/DocView-Corrections02-Final-Native-20261011-105935.
  Manifest SHA 3BC313D8F68296C36D741C4FCED768C645A0095A460FF98E4F1C71423EDEF500.
  Worker SHA DD45F4BD7D06619C350CEF4776549F19FCEA3A0EC63226A48D406E171C7BD7FA.
Полные ZIP hashes и состав — immutable final-handoff.md/report.json А. Не пересобирать/перезаписывать эти каталоги.

Frozen revision41 AnnotationRenderHost не заполнял diagnostics для фактического annotation render. Forwarding header сам по себе этого не исправляет. Missing editor intervals = UNKNOWN. Исправление producer есть только в следующем quality source; не требовать от frozen packages невозможной полноты.
PDFium/Core coverage также не доказана. Whole-action pure-library % не является блокировкой всех остальных проверок; никогда не подменять её selected TIFF union/worker wall.

Final quality package ещё отсутствует. А публикует его после implementation+focused checks; не ждёт финального заключения Б о самом пакете. Б самостоятельно делает baseline/oracle/GUI corrections, затем потребляет exact pair. Замкнутого ожидания А↔Б быть не должно.

## Сценарии и достаточность доказательств

По-прежнему три полных повтора для объявленного comparison route; исходные значения и arithmetic mean. Пилоты и failed attempts отдельно. Нельзя склеить разные incomplete runs в «один полный».
Разрешено разнести диагностику на независимые модули: обычный GUI маршрут, physical resize, heavy-existing-file quality. У каждого заранее собственный manifest/hash/requirements, отдельный entry/owned cleanup и честный coverage. Модуль не заменяет весь сценарий и не снимает его gates. Если физическое восстановление нарушено — остановить именно эту invocation; другие модули запускать только в новом заведомо чистом owned состоянии.
Не понижать обязательный resize в optional ради ALL_PASS. Глобальная полнота остаётся incomplete, пока необходимые модули не пройдены.
Для недоступных heavy IDs — preflight через штатные read paths под зафиксированным principal. Existing-file WPF/worker с simulated metadata допустим как отдельное доказательство качества и lifecycle, не SQL/domain GUI acceptance. Нет нового benchmark corpus/DB mutations. Не выключать auth ради маршрута.

## Владение и сохранение

А: product/build/product tests, прежние own handoff/audit roots. Б: external profiler/quality toolkit/oracles и собственные отчёты. Один файл — один владелец; moving sibling source не импортировать. Контракты согласовывать pinned handoff. docs/tasks/, AGENTS.md, START-HERE coordinator-owned.
Продолжить те же ветки; no merge/main/force/reset/clean/rebase, protected DocumentEditingHostService.cs/legacy/submodules/tags/local-untracked сохранить.
Факсы paused; только codec CCITT samples разрешены. Cache full-page OFF, default Managed, Native alternative/no silent fallback, worker isolation, SQL2008R2 patterns/schemaOFF, ADR0007, SingleInstance/console policies прежние.
Независимый bounded supervisor/owned PID-start-session cleanup, без shared stand lock. GUI input только в проверенное собственное окно. Чужие окна/процессы не менять. При внешнем desktop blocker сохранить диагностику и продолжить независимую часть.
