# A-IMG-PERF-01 — handoff и воспроизведение

08.10.2026, агент А, `codex/agent-a-b15-b18`; product baseline `2c02b540d599e7bebb695ae05d3bc891da826570`. RAM VM расширена до20 900 651 008bytes. Новые OFF/ON измерения относятся к одной post-restart epoch и не смешиваются со старыми latency-сравнениями. Точный статус стадий, ошибки продукта и исключённые trials — в [receipt.json](receipt.json), выводы и сообщение координатору — в [report.md](report.md).

Private artifact root: `$env:LOCALAPPDATA/Temp/docview-img-perf-ce82781169ee4b4695c9bf9017a01208`. Содержит pinned `source`, Release worker,8fixtures, raw JSONL/supervisor/lease/binary hashes и `prepared-verification.json`. Большие изображения и raw artifacts остаются вне Git. Последняя epoch: `final-validation-20261008-053601-3f62fff213224b1eab1d5971a1333ff3`.

Штатные результаты: `self-check`, `cache-contract`, `cache-session`, `ui-presentation`, `ui` OFF, `ui-full-cache-resumed` ON, `ui-lifecycle` OFF, `on-life-final` ON lifecycle, `ui-cache` per-page thumbnail experiment. ON/OFF warm pixels совпали46/46; native full-page calls46/0. Native contracts OFF/ON1/3/8 PASS. Общий OFF=capacity1/ON=n объект хранения остаётся предложением для production; существующий OFF bypass не заменён в этом аудите.

Исключённые trials сохранены: `ui-full-cache` без completion receipts; `ui-full-cache-lifecycle` и `ui-full-cache-lifecycle-resumed` не стартовали из-за длины пути; `on-life` прерван ручным закрытием обоих окон пользователем. Они не заменяют штатные результаты. Wrapper теперь отказывает до создания каталога/lease при Guard temporary path>=260; новые epoch names сокращены. Guard не изменён.

Пустой кадр после6быстрых переходов воспроизведён и OFF, и ON: owner открыт, CanEdit=true, Available, viewport idle, attempted==desired, missing frame>90s. Явный диагностический Refresh восстанавливает кадр. Пользователь поручил сообщить координатору, редактор А не менять. Product/worker/shared roots остаются у Б. Альтернативные библиотеки отложены.

Воспроизведение с новыми короткими каталогами:

```powershell
$artifactRoot = Join-Path $env:LOCALAPPDATA 'Temp/docview-img-perf-ce82781169ee4b4695c9bf9017a01208'
& tools/performance/document-image-editor/Invoke-FinalValidation.ps1 -ArtifactRoot $artifactRoot
```

Admission: свободная RAM>=2.5GiB, диск>=10GiB; Guard/job/timeouts неизменны. Не закрывать тестовые окна вручную: normal close и пустой owned job проверяет harness. Не пересобирать DLL во время native run. Для сборки и syntax checks использовать `Prepare-Validation.ps1`; для завершения восстановленной epoch — `Complete-Validation.ps1` с параметрами из tools README. Все failure evidence сохранять, product FAIL не превращать в PASS при успешном выходе harness.

Перед публикацией проверить scoped format/verify/build, Git diff только в двух audit/tools roots, SHA пользовательского untracked `DocumentEditingHostService.cs`: `3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`. Этот файл не менять и не добавлять в Git. Обычный push только `HEAD:refs/heads/codex/agent-a-b15-b18`; не force. При проблемах DNS допустим прежний process-local Git resolve, без постоянного изменения системы.

Старые9failed-trial files≈2.1GB оставлены вне Git: automatic approval review отклонила recursive cleanup с причиной `blocked by policy`. Inventory в receipt; это не cleanup0 для всей истории. Для завершённых прогонов использовать собственные normal exit/private files/lease proofs.
