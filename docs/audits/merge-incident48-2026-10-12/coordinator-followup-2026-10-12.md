# Координатор: postmerge review и следующее назначение, 12.10.2026

Проверен source **226297956c4ca73a895bbc35055750811e5dc09a** против e0fd450fabd0cd4d9f9810cb40117c522a978b88.
M48-01 (иконки local files) и M48-02 (faulted open task не блокирует дальнейшее закрытие) приняты в пределах source/focused non-GUI проверки. Protected host blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 сохранён.

По agent-a-report.md/json: 157 portable checks, Managed/Native workers по12, сборки WPF/browser. Более поздний raw-logging-merge-publication.md сообщает211 portable PASS и12 published Native checks на source6feae1b. Последний commit2262979 меняет только отчёт. Координатор Windows/.NET/GUI не запускал, локальные Windows evidence и package самостоятельно не исполнял. Это **ACCEPTED_MERGE_NON_GUI_SCOPED**, не production/GUI acceptance.

Отдельное открытое замечание **L49-EXPORT-BACKLOG / P2**: после raw file readback у ManagementEvent нет ProtectedProjection; ManagementSafeExport.Protect исключает не все auth поля. Структурированные Passphrase/PrivateKey/ApiKey с обычным строковым значением могут остаться в объявленном protected export. Raw console/local files этим замечанием не оспариваются. Нужен future end-to-end file→readback→export regression и корректный protected mapping; в пять новых UI приоритетов автоматически не включено.

Пользователь12.10.2026 14:09 МСК назначил: legacy listview вариантов, legacy подписи документа/изображения, legacy внешние/сканерные папки, систематическая потеря foreground после child close, неработающие скрипты загружающихся электронных форм.
Новое задание **A-LEGACY-INTERACTION-49**: [полный scope](../../tasks/agent-a-legacy-interaction-2026-10-12.md). А работает в codex/docview-rewrite, Б WAIT. Целевые GUI проверки нового UI задания разрешены; старое no-GUI ограничение завершённого merge этапа не переносится на него. Full/soak/fax/close122 не возобновляются.

Наблюдения source, не диагноз runtime:
- DocumentContentSurface: horizontal caption-only ListBox variants;
- DocumentSignaturesPane: Expander/DataGrid;
- external-file handoff: до32 явно открытых файлов, не полный folder browser;
- LegacyOwnerWindow: ScriptErrorsSuppressed=true скрывает ошибки, не доказывает отключение JS; NewWindow отменяется;
- OwnedSearchActivation покрывает отдельный поисковый маршрут, не даёт гарантии для всех child windows.
А должен сравнить фактический legacy и воспроизвести реальные отказы. Незавершённые stamp/replacement/fidelity/real-form acceptance и local Save не закрыты.
