# A-DEV-06 — анализ перед изменениями, 07.10.2026

Основание: `docs/tasks/agent-a-search-workflow-8h.md`, coordinator
`4389162b645047d40e255d83ac42652645d1ad80`, ownership revision8.
Переданный picker blob: `44797f398f35f81387274460dea12591b4f3d262`.

Подтверждённые пробелы исходного кода:

- Picker повторно вызывает Close из текущего OnClosing при синхронном Dispose.
  При ошибке cleanup его completion завершается раньше фактического Closed.
- FoundSearch cleanup без finally оставляет окно disabled/open при ошибке
  закрытия дочернего окна и не освобождает остальные принадлежащие операции.
- Lookup показывает предыдущую страницу во время новой загрузки; double-click
  обходит disabled Choose. Завершение загрузки не задаёт фокус, пустой результат
  не отличается в тексте от успешно прочитанного непустого справочника.
- Picker сохраняет текст ошибки предыдущего выбора после успешного нового
  выбора; нет явной кнопки retry после initial-load error (есть context menu).
- SharedMembership откладывает Close, но ошибка cleanup уходит в async-void;
  completion не сообщает её владельцу. Разрешения и записи уже повторно
  проверяются существующим SharedFolderCommandsViewModel/Application.

Существующее сохраняется: SourceDocumentSelectionViewModel возвращает Edit к
reviewed.Xml без нового query draft; zero/error/cancel не создают Found writes.
SearchResultsBrowser проверяет identity, cancellation и query membership при
каждом metadata read. LatestOperation подавляет поздние результаты.
SearchQueryReviewWindow завершает ответ только по Closed и отписывается от
controller; invalidation означает No. Новых DB/API contracts для Б не требуется.

Legacy: SelectDocUniversalDialog.cs, buttonOK_Click/buttonCancel_Click/
buttonChange_Click (OK/Cancel/Retry, исходный XML); DocBlock nested selection.
DIV-008/049/050/051 сохраняются. Исправления lifecycle/ошибок/фокуса не меняют
семантику критериев или server-visible DB operations.

Реализация: один переносимый координатор shutdown с отдельным сигналом Closed;
WPF adapter всегда ставит окончательный Close в Dispatcher queue. Повторный
close/owner shutdown присоединяется к тому же completion. Ошибки cleanup
наблюдаются после Closed; независимые owned resources освобождаются независимо
от ошибки предыдущего. Существующие B-reserved публичные контракты не менять.

Проверки после реализации: sync/async/duplicate/error close, late selection,
cancel initial read/reopen/error/retry и exact retained Edit draft. Один narrow
connected GUI через общий lease; unreadable inventory означает BLOCKED до
запуска. F06/cold-read остаются OPEN без конкретного воспроизведения/причины.

Последующий coordinator review A06-R1/R2 исправлен в source000c684:
identity-safe release и sticky refresh при faulted membership completion,
один observed normal/owner DocumentWork outcome и ранний Closed child latch.
47/47 affected regressions PASS; connected owner/child synthetic GUI3 PASS,
normal exit0/own exit proven/stand release true на tool6f7c450.
Точная provenance и ограничения: [correction report](../audits/agent-a-search-workflow-corrections.md).
Review acceptance, исторический F06 и real catalog-worker cold read остаются открыты.
