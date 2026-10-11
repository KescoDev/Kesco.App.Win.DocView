# B-PROFILING-FOLLOWUP — revision43

Продолжить codex/agent-b-gui-profiling-2026-10-10 после 0bce2088. [Review/порядок43](image-review-followup-2026-10-11.md) уточняет revision41/42. Product source read-only, твои profiler/validation roots прежние.

## 1. Актуальный status и pins

Создать один current-status.md/json в собственном handoff root и ссылаться на него из report.md и progress docs. Исторические receipts/CSV не менять; добавить датированные superseded/erratum ссылки.
- WAITING_PINNED_PACKAGES_REVISION41 закрыто: source8ddc8aa0, final-handoff А54ea74b7, exact paths/hashes в общем review.
- Positive temp PDF export/reopen и print chooser — pilot PASS, не completed matrix.
- Six attempts old runner6a8d6395: 0/3+0/3 full comparable; не публиковать successful backend mean.
- WindowsTerminal topmost причина отозвана: измеренный flag false; это гипотеза overlap/foreground/DPI, не установленная product причина.
- Quality final package ещё ожидается. Baseline162 observations старого538610d не проверяет новое area/detail.
- Последний source0bce2088 новее bundle967fe134 и runtime proofb822f75e. Следующий bundle собрать из зафиксированного текущего runner, выполнить narrow smoke, записать его hash; не переносить старые PASS на новые коммиты.

## 2. Закрыть physical-input pilot до повторения длинной серии

Один доступный документ119 либо125 и короткий route только для конкретной ошибки: own window placement → нужный splitter → hold/release → восстановление → Escape → owned close. Не запускать ещё 3×2 whole series, пока эта настройка не проходит.
До input фиксировать exact PID/start/session/HWND/foreground, DPI/monitor bounds, hit-test owner, focused element; во время gesture — фактический capture owner и geometry. Это нужно для установления причины, а не ослабления guard.
OwnedMouseGesture сейчас проверяет WindowFromPoint на каждом destination point; при captured drag hit-tested окно и получатель input могут отличаться. Исследовать отдельно preview adorner/popup, frame sizing, capture loss. Не объявлять этот механизм причиной текущих ошибок без receipt; не убирать начальную проверку own hit. Если нужен capture-aware путь — проверять фактический capture exact owner и ограниченные координаты, foreground/session/liveness по-прежнему обязательны.
Temporary topmost только своего окна допустим как обратимая setup мера, restore включая exception и original style; ни чужих окон, ни post-hoc объяснения «terminal был topmost».
После одного correction и targeted recheck при всё ещё внешнем blocker завершить invocation с явным SETUP_BLOCKED и конкретными данными. Продолжить независимый quality/core GUI модуль; не сжигать время на одинаковые failed long series. Это не снижает resize до optional и не разрешает global ALL_PASS.

## 3. Состояние миниатюр: проверка отдельно от восстановления

В MouseLane ошибка ThumbnailSelectionOrScrollChangedDuringPhysicalResize теперь сохраняется — правильно. Уточнить проверяемый контракт:
- Снять состояние до, после commit ДО компенсационного restore, после cancel, после cleanup.
- Selection identity проверяется непосредственно; scroll anchor = stable first visible item/page + pixel offset, а не только ScrollPercent.
- ThumbnailStateSnapshot.Matches сейчас использует равенство percent с tolerance .001. При изменении числа колонок/scroll extent процент меняется даже при сохранённом anchor; обратное также возможно. Percent оставить диагностикой, а correctness установить по anchor/geometry с предварительным обоснованным tolerance.
- Cleanup не должен «исправить» product assertion до фиксации. Не менять выделение, чтобы измеряемый шаг задним числом стал PASS.
- Restore original item при virtualization: реализовать bounded realization/ScrollItemPattern если доступно, не предполагать что offscreen original selection уже в UIA descendants. Уважать IsSelectionRequired и сохранить последнее изменение af307e0.
- Если primary gesture failed и затем state mismatch, сохранить ОБЕ ошибки структурированно; сейчас primary строка в MouseLane может быть перезаписана generic state mismatch в finally.
- Проверять page/image identity и итоговую geometry до продолжения. При cleanup failure invocation прекращается incomparable.

Регрессии на изменённый scroll extent при неизменном anchor, реальные потери selection/anchor, первичную ошибку + cleanup ошибку, required selection и offscreen restore.

## 4. Не блокировать все полезные замеры одной веткой маршрута

Сделать отдельные заранее объявленные manifests для core GUI, physical resize, heavy existing-file quality. Каждый запускается в чистой owned invocation; сохраняет свои steps, coverage, failures. Full original route остаётся отдельной полнотой.
Core modules могут проверить search/settings/editor/navigation/export/reopen/print chooser, пока физический ввод blocked. Три одинаковых complete runs такого модуля допускают ТОЛЬКО его среднее; не называть результат full mega-scenario acceptance.
Full comparison после short pilot включает declared required actions на одной pairsource. Старые partial runs не склеивать, failed mean не выдавать за успешный.
Heavy IDs перед запуском проверять штатным read path под конкретным principal. Если отсутствуют в vwДокументы — named access gate, не grant/re-register/отключение auth. Existing-file WPF renderer путь допускается отдельной серией с explicit simulated metadata, если так устроен harness; не подменять им archive GUI.

## 5. Закрыть independent quality без лишнего ожидания

Сейчас можно закончить analytical oracle, thin-line/fractional/polarity expectations, PDF geometry/text/vector/reference, compressed/planar/Wang coverage план и недостающие fixtures существующего разрешённого набора. Маленькие mathematical fixtures допустимы как прежде, новый performance corpus не нужен.
GeometryReference сейчас задаёт физический DPI→96DIP: согласовать с mode-specific EditorDisplayGeometry А. PixelPercent/Fit/PhysicalSize имеют разные контракты; корректный иной режим не считать product bug.
Потребовать от А versioned actual displayed publication contract, но не отказываться от независимой подготовки до package. Worker pixels не доказывают WPF displayed result; latest-request identity/actual frame reference нужны для stale detection.
После exact quality package А проверить новый area path своим oracle; old bilinear mismatches — historical baseline, не area failure. До final сравнения фиксировать applicability/tolerance/quality version. Ошибка oracle/fixture не должна проходить как UNKNOWN success.
Independent PDF ROI oracle: внешний renderer либо analytic known pattern + структурная проверка там, где это покрывает случай; если same-engine common-mode остаётся, явно указать. Threshold до измерения, no tuning под результат.

## 6. Telemetry и результат

Frozen correction annotation producer gap известен; editor pure-library UNKNOWN ожидаем до quality producer. Не делать exhaustive coverage условием всех остальных метрик.
Request/parent/GUI identity, clock validity/loss и actual backend обязательны для соответствующих выводов. Selected TIFF all-call union не whole-action library % и не exclusive CPU. Worker-only timing inclusive launch/hash/exit, own GUI overlap исключает comparative performance вывод.
Не запускать benchmark одновременно со своим GUI pilot. Нет shared stand lock; запуск sequential внутри твоей работы, external overlap честно recorded/incomparable.
Следующий handoff: current status/index, exact latest bundle, short pilot result, подтверждённые product reproducers для А и отдельно harness/setup issues; затем три complete per-backend appropriate route на exact pair.
Все source/result/package pins и raw individual outcomes сохранить вне TEMP; safe summary в Git. External domain/device gates отдельно. Факсы paused, product edits/merge запрещены.
