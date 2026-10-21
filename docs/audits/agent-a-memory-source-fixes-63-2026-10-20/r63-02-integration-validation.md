# R63-02 — проверка объединённого кода, 21.10.2026

Проверен product pin `668e46a6` в `codex/docview-rewrite`. Его полное дерево совпадает с executor pin `b52fcb2c3a66d70db5ea1fd68d38c93a1efcef3f`: UI-исправление `c2c364aa` и ограниченное дочитывание фонового ответа `668e46a6`. Исполнитель R63-02 — Astra medium, ревьюер — Astra high. Результаты: [JSON](r63-02-integration-validation.json).

## Проверки

- **214 Native + 214 Managed PASS**, ошибок и пропусков нет. Фильтр включает snapshot lifetime/budgets, mismatch/notification, page range, session/cache, renderer cancellation, TIFF/PDF compatibility, preview navigation/detail и новые background transport/lifecycle случаи. Полная строка фильтра сохранена в JSON. Managed — дополнительная совместимость; проверки с Native guards внутри тестов не доказывают одинаковые recovery capabilities.
- Native Release WindowBenchmark собран без ошибок. 452 предупреждения сохранены в локальном build log; сборка без предупреждений не заявляется.
- Один отдельный конечный GUI-прогон Native PDF1000: естественное открытие main/Ctrl+W, без восстановления страницы, **13 UI checks PASS**, включая восемь проекций текущего кадра, ввод/Enter/dropdown, сохранение binding, быструю смену страницы и вложенную обработку Dispatcher.
- Фактическая геометрия: main Maximized 2576×1408, child 1000×700. FullPageCache OFF, fake SQL/outbox. Исходник открыт один раз, прочитано 50 829 781 байт, после закрытия reserved source bytes = 0.

GUI-прогон выполнен сразу после сборки и содержит дополнительные функциональные проверки. Он **не входит в сопоставимую серию производительности**. Его initial-image 3296,6742 мс и остальные времена сохранены в JSON, без исключения медленных значений. Измеряется готовность кадра на UI-потоке и отдельно очередь Dispatcher; paint latency и завершение будущих асинхронных запросов не измерялись.

## Воспроизведение и локальные доказательства

```powershell
$proof = Get-Content docs/audits/agent-a-memory-source-fixes-63-2026-10-20/r63-02-integration-validation.json -Raw | ConvertFrom-Json
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -p:DocViewTiffBackend=Native --filter $proof.Filter --logger 'trx;LogFileName=r63-02-combined-native.trx'
# Дополнительная совместимость: тот же filter с DocViewTiffBackend=Managed.
```

Локальные TRX: `tests/DocView.Tests/TestResults/r63-02-combined-{native,managed}.trx`. Build/test logs: `C:\docView_migration\artifacts\r63-02-combined-{native,managed}.log`, `r63-02-final-root-build.log`. GUI: `r63-02-final-root-validation.json` и `.trace.txt` в том же каталоге artifacts. Helper: `tools/validation/memory-source-63/WindowBenchmark`; wrapper: `Invoke-WindowBenchmark.ps1` с конечным supervisor deadline.

GUI flags: `DOCVIEW_A63_ORIGINAL_PACING`, `DOCVIEW_A63_CHECK_SELECTOR`, `DOCVIEW_A63_CHECK_PROJECTION`, `DOCVIEW_A63_REPEAT_NAV`, `DOCVIEW_A63_SETTLE`, `DOCVIEW_A62_NATURAL_OPEN` = 1; NormalGeometry и subscriber/dispatcher trace выключены. Переменные задавались только процессу проверки и восстановлены после выполнения.

## Сохранность и передача

Финальное независимое ревью **Astra high: ACCEPTED в проверенном объёме**, подтверждённых незакрытых P0/P1/P2 нет. Проверены product `668e46a6` = `b52fcb2c`, docs `aee25729` / `f71d6ab0` и уточнения текущего summary. Ревьюер отдельно сверил все 15 performance samples, статистику, pixel parity, natural PDF/TIFF controls и итоговые TRX; build/GUI самостоятельно не запускал. R63-02 передаётся координатору как устранённая в измеренном navigation scope; окончательная приёмка координатором ожидается.

Protected host проверен только по Git metadata: blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Пользовательские untracked host, `tools/validation/merge-only-09/` и оба stash сохранены. После GUI отсутствуют WindowBenchmark/ImagingWorker processes; **STAND_RELEASED** явно передан исполнителю. Публикация дистрибутива не выполнялась. Live-domain/SMB/production SQL, A61 и same-size replica identity этой проверкой не закрываются.
