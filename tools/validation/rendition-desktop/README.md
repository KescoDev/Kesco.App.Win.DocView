# Existing rendition / printed replacement desktop

`Test-DocViewRenditionDesktop.ps1` запускает только новый standalone DocView
с отдельным GUID scope, full-page cache off и неизменными общими supervisors.
Никаких SQL imports/schema checks, изменений SMB/ACL или native save calls.
Проверять занятость общего Windows/SQL стенда перед запуском; не запускать
параллельно с другим агентом или SQL/save integration suite.

```powershell
& tools/validation/rendition-desktop/Invoke-RenditionDesktopMatrix.ps1 `
    -ArtifactDirectory (Join-Path $env:TEMP ('docview-rendition-matrix-'+[guid]::NewGuid().ToString('N')))
```

Матрица последовательно выполняет семь случаев на local и marked UNC (14):
Full, CancelPicker, CancelForm, CancelReplacement, DirtyCancel, Unknown,
CloseReview. Каждый child имеет независимые 600-second scenario/65-second
step deadlines; собственные UIA действия ограничены восемью секундами.
Неожиданное меню/диалог/необработанный state не может дать успешный бесконечный
прогон. Native input разрешён только собственному PID/actual HWND.

Full проверяет add rendition → first printed/main → repeated printed/non-main
replacement, точный metadata/history/main fallback и обновлённый список.
DirtyCancel требует отдельный draft review и проверяет прежний dirty editor
после Cancel. Unknown теряет ровно один rendition response после catalog
publication, блокирует следующие writes, переоткрывает тот же scope и проверяет
точные identities/read-only recovery/explicit completion без нового файла.
CloseReview закрывает root во время принадлежащего ему confirmation.

Принимается только actual zero root exit и завершение tracked workers без
forced cleanup. Число operations и hashes исходника/прежних canonical files
проверяются после actual exit. Cleanup при failure касается только своих PID;
он не является PASS и не удаляет durable evidence. JSON/TRX/PNG/logs остаются
в private TEMP и не коммитятся. Первый failure сохраняется, повтор использует
новую директорию. Не складывать результаты повторов в количество уникальных
сценариев и не выдавать stand/source-reference evidence за production parity.

Закрытый `DOCVIEW_SAVE_RENDITION_RESPONSE_LOSS=None|Once` относится исключительно
к существующему standalone fault seam; обычный/native запуск его не читает.
Он действует лишь на точный OperationId текущего rendition review, не на seed.
Scope задаётся уже существующим `DOCVIEW_SAVE_SUBSET_SCOPE` (GUID N), не путём.

Тесты `DocumentRenditionDesktopTests` отдельно проверяют portable admission,
target/source capture, stale/revoked/type/history/occupied-source cases, disposal,
both MakeMain и sole printed replacement на actual worker. All-matching proof и
DSP/signature guards имеют pure contract tests. Это дополняет GUI и не является
заявлением о matched legacy executable. Формы остаются у А до передачи Б.
