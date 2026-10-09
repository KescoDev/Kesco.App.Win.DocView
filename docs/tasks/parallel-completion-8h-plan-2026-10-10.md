# Два автономных пакета примерно на 8 часов — 10.10.2026

**PREPARED_NOT_ACTIVE. Сейчас действуют MERGE-ONLY-07 для А и WAIT_MERGE_ONLY_07 для Б.**
Подготовка пакетов не отменяет узкую проверку merge и не разрешает функциональные edits в integration.

## Активация координатором

1. Принять report.md/json MERGE-ONLY-07: complete=true, PASS_MERGE_ONLY, remaining_merge_defects=0; проверить exact tested/final product, новый product diff после проверки и Windows evidence. FAILED/INCONCLUSIVE не обходить.
2. Создать обе новые ветки от **одного accepted integration SHA**, включая сохранённые исправления merge и отчёт. Будущий SHA пока неизвестен; прежний product bd56399b5ae19471bdf5305dbc56835c324471af — исходная проверяемая база, не автоматическая финальная база запуска.
3. Опубликовать activation marker с accepted SHA/tree, branches/task IDs и ownership32, затем обновить START-HERE/AGENTS/state. Проверить существующее имя перед созданием; не перезаписывать чужую историю.
4. Обычная работа агентов только после этого. Новые ветки сейчас **не созданы**, будущие задания не запущены.

| Агент | Будущая ветка | Задание |
| --- | --- | --- |
| А | codex/agent-a-desktop-integration-2026-10-10 | [A-DESKTOP-INTEGRATION-08](agent-a-desktop-integration-8h-2026-10-10.md) |
| Б | codex/agent-b-native-contracts-fax-2026-10-10 | [B-NATIVE-CONTRACTS-FAX-08](agent-b-native-contracts-fax-8h-2026-10-10.md) |

Восемь часов — план полезной нагрузки, не формальная отсидка. Каждый основной пакет имеет acceptance и резерв. Завершение одного пункта не завершает пакет; external gate блокирует только связанный пункт. Не обещать точно восемь часов или гарантированную готовность production.

## Будущее исключительное владение (вступит в силу только после activation)

| Файлы/область | А | Б |
| --- | --- | --- |
| Program*.cs, FeatureEntryPoints.cs, MainWindow*.cs, DocumentWindow*.cs | Все общие entry points/composition/menu/клавиатура/настройки/жизненный цикл | Read-only; exact typed handoff |
| ArchiveShellViewModel, ArchiveWorkspaceViewModel, shared command registration | Единственный владелец | Read-only |
| Application/Preferences, Infrastructure/Preferences, Persistence/Preferences, Core/Preferences, WPF/Preferences; DataAccess и common logging/startup | Единственный владелец; только необходимые integration fixes | Read-only; использовать готовые DS/publisher/contracts |
| Signatures roots всех новых слоёв, включая JsonSignaturePreferencesStore и соответствующие signatures tests | А: MessageOnEndSign/chooser/post-commit source contract и подключение | Read-only |
| WPF/ElectronicForms/NativeElectronicFormPrintDesktop.cs (включая объявленный в нём chooser); Core/ElectronicForms/ElectronicFormPrintChoiceViewModel.cs | А: согласованные print UI/lifetime bindings | Б read-only, предложения при дефекте |
| Infrastructure/ElectronicForms, Application/Domain/Persistence ElectronicForms print contracts; WPF/ElectronicForms/ElectronicFormPrintWorker.cs, ElectronicFormEmfRasterizer.cs | Read-only consumers | Б: renderer/media/source contracts/узкие подтверждённые исправления; существующие public APIs сохранять |
| Infrastructure/Printing, WPF/Printing, printer catalog/UDC composition и output PrintFeatureFactory/PrintWindow | А: интеграция готового worker/delivery; не менять protocol incompatibly | Read-only; protocol потребности только handoff |
| WPF DocumentSave/NativeDocumentSaveDesktop*.cs; Application/Infrastructure/Persistence DocumentSave и DocumentArchiveMutations; Core/WPF DocumentSave views | Read-only consumers существующих портов | Б: business/save/recovery internals и собственный UI |
| Domain/Application/Infrastructure/Persistence/Core/WPF Fax; WPF/DocumentSave/NativeFaxDesktop*.cs | Read-only consumers; только Program factory wiring | Б: native recipient/business flow; FaxSettings preferences из строки выше остаются у А |
| Functional DocumentEditingRuntime save bridges/artifacts | Read-only, wiring через существующие API | Только точечный business fix в native save bridge, без общего editor/decoder refactor |
| Protected DocumentEditingHostService.cs, legacy/submodules/schema/серверные компоненты | Read-only | Read-only |
| Native overwrite ADR0007 / серверный контракт | Не пересматривать | Исследование и decision proposal; канонический ADR меняет координатор после решения |
| Tests/tools/docs | Новый root desktop-integration-8h; existing signature/preference/command/print-composition tests | Новый root native-contracts-fax-8h; existing fax/native/save/renderer tests |
| Общие AGENTS/state/ownership/migration CSV/canonical DIV | Координатор; предложения отдельно | Координатор; предложения отдельно |

Новые файлы создаются внутри своего scope. Иные shared files read-only до точного назначения; при совпадении имён owns exact row выше имеет приоритет. Program signature factory меняет А; NativeFaxDesktop Б не вправе менять Program. Print composition А использует renderer из accepted baseline; новые исправления Б приходят позднее через exact handoff. Ветки должны независимо собираться без moving imports.

## Связь и проверка результата

- А использует уже слитые B-NATIVE-FORMS-07 методы. Б не должен ждать завершения меню для fax/save/contract работы: новые фабрики проверяются через собственный owned WPF harness.
- Взаимодействие через docs/handoffs/agent-a-desktop-integration/ и docs/handoffs/agent-b-native-contracts-fax/; одна таблица port/signature/preconditions/owner/cancellation/cleanup/injection point/test. Никаких параллельных правок общего файла.
- Shared SQL/логирование/error handling не дублировать; Unknown никогда не превращать в auto retry.
- Самостоятельный пакет закрывается only scoped; общий merged entry acceptance и B20 требуют последующей интеграции/проверки координатора.
- Если новый merge-only defect обнаружен уже после activation, указать affected source и сообщить координатору, не переписывать accepted baseline/чужую ветку.

Основные оценки: А 8ч, Б 8ч; резерв каждого 2–3ч доступной работы при быстром выполнении/внешнем блокере. Резерв не даёт права расширять доступ к домену или менять бизнес-правила.
