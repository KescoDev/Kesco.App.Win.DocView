# Статус 10.10.2026: handoffs объединены, прежнее ACTIVE назначение окончено

Оба результата включены в bd56399b5ae19471bdf5305dbc56835c324471af. Сейчас А выполняет [MERGE-ONLY-07](agent-a-merge-only-validation-2026-10-10.md) в codex/docview-rewrite, Б WAIT_MERGE_ONLY_07. Следующий функциональный этап только после PASS/review; нижеследующий пакет/план исторический и повторно не запускается.

---

# Разделение после MERGE-ONLY-06

Указание пользователя 09.10.2026 19:49 МСК: в docview-rewrite — только исправления ошибок объединения; затем два максимально самостоятельных больших пакета в разных ветках.

## Условие перехода

А выполняет [MERGE-ONLY-06](agent-a-merge-only-validation-2026-10-09.md) в codex/docview-rewrite. Координатор проверяет завершённый report/json, точный tested SHA/tree, причинность исправленных merge defects, affected build/tests/actual WPF и owned cleanup. **PASS_MERGE_ONLY и 0 remaining_merge_defects** позволяют разделение. Pre-existing gaps не являются препятствием: они входят в будущие пакеты. INCONCLUSIVE/FAILED_MERGE не переименовывать в PASS; продолжить только узкую correction/verification.

Если integration после проверенного SHA содержит только coordinator/report docs, допустимо создать ветки от текущего integration, отдельно зафиксировав tested product. При других product edits потребуется проверка изменившихся seams. Нельзя переносить старый PASS на новый код.

## Ветки после успешной проверки

| Агент | Запланированная ветка | Пакет |
| --- | --- | --- |
| А | codex/agent-a-runtime-settings-2026-10-09 | [A-RUNTIME-SETTINGS-07](agent-a-runtime-settings-completion-2026-10-09.md) |
| Б | codex/agent-b-native-save-forms-2026-10-09 | [B-NATIVE-FORMS-07](agent-b-native-save-forms-completion-2026-10-09.md) |

**ACTIVE, revision 30.** PASS_MERGE_ONLY принят; обе ветки созданы ровно один раз от общей базы; задания/START-HERE/AGENTS/state опубликованы и проверены readback. Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся). Activation SHA **df9597cc5af7a28b1878c64351427f3f192e911b**; completed marker — post-merge-transition-completed-2026-10-09.json. Переход повторно не выполнять. Существующее имя сначала проверить; историю/локальную работу не перезаписывать. Старые refs не удалять автоматически. После выдачи обеих задач условное наблюдение отключить.

## Исключительное владение

| Область | А | Б |
| --- | --- | --- |
| Program.cs, StartupCommandLine, MainWindow.cs/Startup/Layout, DesktopLanguagePresentation | Изменяет | Только читает; typed handoff при необходимости |
| DataAccess assembly, role factories/executors, SQL diagnostics/logging/splash | Изменяет | Пользуется существующими API, не меняет |
| Preference/Application/Infrastructure stores, non-Work load ordering, language/layout/command settings | Изменяет | Не меняет |
| ArchiveShellViewModel/ArchiveWorkspaceViewModel и shared command/menu registration | Изменяет | Передаёт требуемое подключение через handoff |
| NativeDocumentSaveDesktop*, DocumentSave/ArchiveMutations, соответствующие Persistence providers и business tests | Не меняет | Изменяет |
| NativeFaxDesktop*/NativeIncomingDesktop*, Fax display/filter preferences | Только settings/admission consumers, без save logic | Не меняет, использует existing save ports |
| ElectronicForms Application/Core/Persistence/WPF, MainWindow.ElectronicForms.cs, DocumentWindow.Actions.cs | Не меняет | Изменяет |
| DocumentWindow.cs/Preferences/LoadPreferences/ThumbnailPreferences и ViewModel | Изменяет | Не меняет; additive adapter в своих roots |
| MainWindow.Features.cs и FeatureEntryPoints.cs | Не меняет | Изменяет для owned native/form entry points |
| DocumentEditingRuntime native save/mutation bridge, editor output producer contracts | Только свои presentation preferences; functional roots read-only | Только необходимые save/forms bridges, без настройки/logging refactor |
| DocumentContentSurface/DocumentEditorSurface preferences и визуал | Изменяет | Не меняет |
| Imaging eform print producer/renderer handoff и mutation/save-specific workers | Не меняет | Изменяет |
| Application/Infrastructure Startup, legacy launch/IPC и startup diagnostics R09 | Изменяет | Не меняет |
| Core csproj/WPF csproj/общие build props | А, только обоснованно | Не менять, требование в handoff; новые файлы используют default glob |
| DIV | Новые свободные 166–199 | Новые свободные 202–249 |
| migration-progress.csv/coordination-state/ownership/AGENTS | Координатор; А/Б дают изменения в своих progress proposals | Координатор |
| docs/legacy-divergences.md | Не конкурентно редактировать; additions в docs/proposals/agent-a-runtime/ | Additions в docs/proposals/agent-b-native/ |
| tools/tests/docs | Собственные runtime-settings roots; существующие prefs/startup/DB tests | Собственные native-save-forms roots; существующие save/forms/mutation tests |

Protected DocumentEditingHostService.cs, legacy и submodules не переданы ни одному исполнителю. Общие файлы вне таблицы остаются read-only до точечного назначения координатора. По умолчанию нельзя редактировать файл, который затронул другой агент, даже если изменение маленькое.

## Связь без ожидания и конкурентных edits

Оба пакета должны собираться отдельно от accepted baseline. Публичные изменения additive/backward-compatible. Не переименовывать и не удалять чужие contracts. Б не должен ждать готовности новых DB/logging компонентов А: реализует native business work через существующие executor ports и свои controlled fixtures. А не должен ждать новых mutation/eform implementations Б: завершает startup, diagnostics, settings, IPC и UI/runtime proof.

Если требуется composition у А: Б описывает точный typed call/signature/lifetime/constructor delta в своём integration-handoff, оставляет собственный adapter independently testable и продолжает остальной backlog. Не создавать дублирующий logger/resolver/artifact/journal. А не импортирует moving B ref; общий integration выполняется после exact handoffs/review координатором. В ходе работы можно передать маленький законченный immutable contract patch отдельно по точному решению координатора, без передачи владения большим общим файлом.

Длительность задаётся полным полезным scope пакетов. Продолжать все независимые пункты без остановок после каждого небольшого коммита. Не раздувать работу повторением полного suite, временными заглушками, формальными docs-only checks или ожиданием другого агента.

## Приёмка больших пакетов

Каждый отдаёт свой report/JSON, exact SHA/tree и check→finding mapping, public contract handoff, progress/DIV proposals. Production/native-domain/USER_DEFERRED gates отдельно. Все pre-existing findings распределены; итоговый combined merge и affected seam validation — координатор. Ни один агент не объявляет B20 завершённым поверх открытого другого пакета.
