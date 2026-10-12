# Dispatcher: расширение только Error-сообщений

Прямое поручение пользователя: подробности добавлять только на LogLevel.Error. Product **202d0e9726a3419ee3933549bdc90865f3eb0697**, tree **c939b26268e8272db38a0a6ee8b0e2bffe3c5b85**, прежняя A ветка.

При реальном paused first-chance и при каждом UI failure добавлены связанные по IncidentId/stage/failure number Error events:

- **1017 DispatcherFailureContext**: фаза shutdown, время от начала observer, exception TargetSite, версии .NET/WPF, managed/native thread IDs, ThreadState, SynchronizationContext type и начало/завершение dispatcher shutdown.
- **1019 DispatcherFailureWindowContext**: тип окна/его HWND, loaded/visible/active/enabled, MeasureValid/ArrangeValid, фактические размеры/WindowState, типы keyboard focus/mouse capture, resize deferral и текущая desktop correlation. Текст контролов и заголовки окон не читаются, foreground/focus не меняется, layout не запускается.
- **1018 DispatcherFailureWorkContext**: первый fatal/HResult, активные DB/page scopes, resize operation/generation, оценка managed allocation и heap/memory-load/threshold из **последнего GC snapshot**, без принудительной GC.

Это три небольшие структурированные части одного error context: разделение сохраняет поля под пределом32 у общего logger даже при обычных borrowed scopes. Existing exception/origin chunks1024 и common ILogger сохранены. Information/Debug/Critical templates/severities не расширялись. Hooks/таймеры/опрос очереди/постоянное логирование нормальных UI-операций не добавлены; snapshot производится исключительно при ошибке. Ошибка диагностики не меняет исходное исключение и terminal close ownership. Порог ротации10 MiB сохранён.

Release build и targeted Paused53/Fatal52 receipts — в [dispatcher-error-detail.json](dispatcher-error-detail.json). Paused proof проверяет именно Level=Error и наличие последних полей каждой части после записи в JSONL, полную before-unwind origin chain и один close. Fatal52 проверяет реальные Program.Main/MainWindow с десятью dispatcher faults, новые error snapshots и terminal drain. Synthetic framework reentry остаётся handler/diagnostic проверкой; исходный редкий paused incident **UNKNOWN_CAUSE**, предыдущие failed48-page layout probes не переобъявляются PASS. No full suite/benchmark/GUI foreground retry/publication/DB mutations, protected source unchanged; own guard finally released, user untracked preserved.
