# B-GUI-PROFILING-CORRECTIONS-02 — исправить измеритель и повторить широкий GUI-аудит

Ветка codex/agent-b-gui-profiling-2026-10-10. Продолжить после 7f8173bd3c55ba29ef6cacf31ac7bd7b6340b266. Прочитать AGENTS.md и [общий порядок revision41](image-profiling-corrections-2026-10-11.md). Product source read-only; факсы paused. Merge не выполнять.

Владение: tools/validation/gui-profiling-01/, tests/DocView.GuiProfiling.Tests/, docs/performance/gui-profiling-01/, docs/handoffs/gui-profiling-01/, новый docs/audits/agent-b-gui-profiling-corrections-02-2026-10-11/. Product/build/shared tests меняет А. Это продолжение общего аудита работы приложения с изображениями, не только TIFF benchmark.

## 1. Устранить подтверждённые дефекты runner

1. Invoke-DocViewGuiProfile.ps1 строки 51–57: убрать предположение Runner/bin/Release/net10.0-windows/Runner.exe. После А Directory.Build.props вывод идёт в bin/tiff/<backend>. Получать фактический TargetPath либо использовать явный owned output каталог. Не искать первый попавшийся Runner.exe и не запускать stale binary. Проверить источник, bundle без SDK и explicit RunnerExecutable; записывать hashes исполняемого файла и assembly. Сборка automation не должна непреднамеренно требовать native shim продукта.
2. Program.cs Measure: UNAVAILABLE сейчас не сбрасывает passed. Ввести однозначные required/optional/negative outcomes. Required UNAVAILABLE/SKIP/ERROR/TIMEOUT => incomplete/failed acceptance и отсутствие successful mean. Optional NOT_APPLICABLE допустим только как заранее объявленная неприменимость, не замена отказавшему обязательному шагу. CompletedRoute означает достижение конца, AllRequiredActionsPassed — отдельная полнота. Сверять ожидаемый manifest шагов с actual: ветвление/ранний continue не должно скрывать пропущенные шаги.
3. ResizeMainPanel: snapshot исходной geometry, focus, relevant preferences; try/finally owned restore с отдельным конечным deadline. Если restore не удался — сохранить первичную и cleanup ошибки, пометить run incomparable, не продолжать как будто состояние восстановлено. Учесть clamps/min-max и возможную модальность/стартовое news window до gestures. Не менять произвольно пользовательские DS/preferences.
4. SendMessage keyboard route не доказывает physical drag. Для обычного keyboard теста подтвердить доставку нужному focus/window и actual geometry; для mouse-drag отдельный маршрут с проверкой PID/starttime/session/foreground. При потере владения прекратить ввод и освободить принадлежащее runner состояние кнопок, не вводить в чужие окна.
5. Проверить ID-search по реальным SourceSearchWorkflow/SourceSearchWindow/child editor. Записать какой именно predicate даёт timeout, focus/owned window state и operation IDs. Ошибки runner исправить, product reproducer передать А. Не увеличить timeout вместо диагностики и не считать 30 s безответствием приложения автоматически.
6. Deadline по умолчанию сейчас 300 s, а все routes заняли 303–407 s. Задать пригодный конечный default/budget (например 900 s, как в README), сохранить per-step limits и outer supervisor; настройки отражать в manifest. Никакого бесконечного ожидания.
7. Убрать hardcoded Backend=MANAGED_BASELINE_SOURCE_PACKAGE из итогов новых сравнений. Проверять requested/compiled/actual worker identity и hashes; mismatched/unknown identity запрещает backend comparison.

Написать focused regression checks для false PASS/missing steps, outcome aggregation/averages, failed restore, path resolution/stale runner. Они должны ловить реальную ошибку, а не зеркалить implementation. Actual source launch проверить с exact новыми build props А в отдельном validation checkout по общему порядку. Не merge ветки.

## 2. Исправить отчёт, сохранив историю

Добавить датированное erratum к прежнему report.md: оба main-panel resize дали TIMEOUT/PASS/TIMEOUT. CSV/JSON и narrative нового отчёта генерировать из одного набора raw receipts, с проверкой соответствия.
Сохранить старые raw series и факты: 233 × 3; 30 print ERROR и 7 TIMEOUT всего; successful mean отсутствует. Среднее старого GUI wall 358899.7802666667 ms не смешивать с supervisor mean 360724.3147666667 ms.
Не ретушировать провалы, не переименовывать прежний failed baseline в passed после изменения классификатора. Новая логика => новая immutable серия с runner hash.

## 3. Довести whole-GUI coverage

Использовать существующий manifest из 11 файлов: 119/200 pages, 37314/TIFF1000, 37316/PDF1000, mega TIFF/PDF, прочие TIFF/PDF и malformed fixture. Подтвердить актуальные binding/page counts/hashes, не создавать новый нагрузочный корпус.
Покрыть открытия/переходы/zoom/rotation/thumbnail reflow/editor mutations/undo-redo/cancel-close-reopen, свойства и доступные связанные формы. Проверять actual final result, а не только не пустой BoundingRectangle.
Добавить безопасный temporary export/convert → reopen → проверка page count/geometry/orientation и выборочных rendered pixels/содержимого на существующих источниках. Источник неизменен; не писать поверх архива, не отправлять физическую печать/почту. Если operation недоступна по реальному контракту — explicit gate, не подмена открытием chooser и Cancel.
Проверить crop/annotation/stamp и остальные заявленные поддерживаемые операции на имеющихся разрешённых примерах там, где capability реально существует. Нет данных/права/функции — показать coverage gap, не выдумывать PASS и не генерировать новый корпус.
PNG/JPEG/BMP включить только если найдены уже существующие доступные файлы; прежнее отсутствие честно сохранить. Цель охватывает все доступные форматы, а не только TIFF.
Print preparation: захватить typed refusal из диагностики А и связать с шагом. Expected negative cases выделены заранее, положительный print-chooser route должен либо реально пройти, либо остаться named gate. Не переопределять все 30 отказов как ожидаемые задним числом.

## 4. Resize и измерения

Добавить actual mouse gestures для Editor thumbnail lane, preview, main panels, frame sizing на existing 200/1000-page TIFF и тяжёлом PDF. Проверить длинное удержание без движения, много delta, release, Esc, lost capture/close; keyboard/maximize/DPI — отдельные пути.
Измерять interval удержания и release→готовность отдельно, лёгкую обратную связь, resize-driven expensive request counts, final geometry/selection/scroll anchor. Одна final generation может законно породить несколько загрузок видимых thumbnails. Не объявлять ноль всех SQL/decode в процессе, если идёт независимая работа.
Проверить предложенный А lifecycle, а не только скорость окончания старого TransformPattern. Текущие 10–12.4 s — compound reflow + scroll + restore, 8.921 s rotation — четыре поворота.
Добавить worker peak memory/CPU/handles только для своих процессов, наряду с primary; overhead/доступность указать. WM_NULL не называть FPS/paint latency.
Pure-library share вычислять только по доказанным correlated intervals/clock/completeness из handoff А. Union пересечений, не сумма вложенных durations; direct library call occupancy не равна codec CPU. Нет интервалов/корреляции/полноты => UNKNOWN, не ноль. Остаток времени не называть exclusive WPF. Сохранять 3 individual shares и их arithmetic mean отдельно от ratio of total durations.

## 5. Выполнение и сравнение

Сначала исправить runner и выполнить короткий bounded pilot на существующем package. Опубликовать промежуточный self-contained automation bundle + hashes и reproducible diagnostic handoff А, затем продолжать.
После exact final packages А — одинаковый полный маршрут трижды Managed и трижды Native, тот же source/tree/runner/corpus/settings, последовательные primary в сеансе. Order/cache/observer policy объявить заранее, OS cache не сбрасывать.
Не сравнивать старый Managed product 538610d с новым Native как эффект библиотеки. Исправления продукта отдельно от backend factor. Не перемешивать разные hashes внутри серии.
Полные 3 successful observations требуются для successful arithmetic mean. Неуспешные попытки показывать отдельно с их observed mean. Для всего приложения никакого ALL_PASS при missing required steps или непроверенной исходной геометрии.
Если пакет А недоступен, закончить самостоятельные пункты и handoff; статус только dependent comparison WAITING_PINNED_PACKAGES. Старые пакеты можно использовать для пилота, но они не подтверждают исправления А.

## 6. Итог

Новый report.md/report.json + raw-step-derived CSV: три исходных значения/исхода, mean, coverage, дефекты по слоям с воспроизведением и статусом, package/source/runner/route/corpus hashes, runtime backend, environment/options, worker/main resource observations, integrity/cleanup и оставшиеся gates.
Evidence вне TEMP; оригиналы не удалять. Секреты/исходные документы не публиковать в Git. Сохранить первичный cleanup outcome и отдельный postmortem, PID reuse не считать утечкой без start time.
Издать обновлённый self-contained bundle и точную команду запуска, провести smoke без SDK, hash verify и normal source launch. Обычный push только своей ветки. Не менять product, не выполнять merge, не объявлять полный успех при unresolved correctness gates.
