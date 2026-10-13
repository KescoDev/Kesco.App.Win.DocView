# Б58: итоговая проверка дополнения workflow/native icons

Дата: 13.10.2026. Запрос пользователя: «Б отписался проверь».

## Решение

Б58 и дополнение B58-WORKFLOW-PANEL-FOLLOWUP приняты в проверенном объёме. Новых замечаний к Б не выявлено. Б ожидает итоговую совместную проверку А; дополнительных прогонов/изменений без конкретного замечания не требуется. Product merge пока НЕ выполнен.

А продолжает A58 в прежней ветке. Во время публикации review А применил переданный Б патч ресурсов браузерных проектов в d501e429; изменение проверено по source diff (ниже). Отдельный финальный отчёт А58 на проверенном HEAD отсутствует. Наличие новых коммитов А не считается итоговой приёмкой R58-01/R58-02.

## Проверенные версии

| Назначение | Commit |
|---|---|
| Б: просмотренный HEAD с отчётом | `07362c5bb59611ed677d33fa6c16449632ae12a9` |
| Б: окончательный product/helper pin | `6722a1f8c394a38494937ad2d526c72dccef6e4f` |
| А: наблюдаемый HEAD после обновления во время review | `d501e429b056f21614de4012a0362c23984444b0` |
| А: замороженная версия в доказательствах Б | `1a9b5379d9f8507a2cdad4fc77ac99084079fa68` |
| Integration до этой docs-only публикации | `e0c1af5ba2b2b75a4246cf72af882b6822d9b668` |

Проверены изменения исходников Б после предыдущей приёмки, report.md/report.json, followup-native-proof.json, followup-overlay-manifest.json и followup-test-receipts.json из `docs/audits/agent-b-premerge-corrections-58-2026-10-13/`. Координатор не запускал Windows/.NET проверки повторно; результаты ниже — проверенные материалы агента.

## Результаты

1. **Workflow producers закрыты.** ElectronicFormCreationViewModel и ElectronicFormEditorViewModel теперь устанавливают RoutePanel в реальных асинхронных операциях. Типы/договоры относятся к List; загрузка/очистка формы — к Browser. Учтены переключение фаз, вложенный Content scope, остановка и изоляция владельцев. Новые тесты вызывают настоящие VM-команды с контролируемыми службами.
2. **40 целевых тестов: 40 passed, 0 failed, 0 skipped (Managed).** Прогон включает шесть новых workflow cases. Он относится к combined tree `695082d7a885d9cab35fbdd273bed2ef182923f1` (Б a3f26e01 + А1a9 + явный project patch).
3. **Иконки MSHTML owner/popup подтверждены native proof.** Финальные проверки WM_GETICON для обоих размеров прошли; время жизни icon handles привязано к окнам. Итоговый native/build combined tree `100ade5544e8ae17be807654dab9f9a72f4ab4e1` включает последние native overlays Б6722. Manifest различает исходный checkout, overlays и helper pin.
4. **Chromium успешно собран: 0 ошибок/предупреждений. Runtime не запускался.** Это не доказательство поведения Chromium на стенде. Отдельное popup-окно текущая Chromium policy не разрешает.
5. Native fixture сохраняет проверку GET-параметров, активных элементов, локального ожидания/освобождения, idle WebSocket/polling. Реальная производственная форма и причина её выгрузки с SignalR остаются неподтверждёнными; fixture не подменяет такую приёмку.
6. R58-03 остаётся закрытым в ранее принятом объёме. SQL timeout/deadline не изменены. Protected host проверялся только по tree metadata; содержимое не читалось.

## Обязательное завершение А58

**Патч `docs/handoffs/agent-b-58/browser-icon-projects.patch` из Б6722 уже применён А в d501e429b056f21614de4012a0362c23984444b0. Повторно применять не нужно.** Patch blob: `f7c5bbb93d10b8a87c88c49c95423a8958d22cf5`.

Файлы принадлежат А:

- `src/DocView.Browser.Host/DocView.Browser.Host.csproj`
- `src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj`

В обоих нужны ApplicationIcon и EmbeddedResource из `../DocView.Presentation.Wpf/Assets/Shell/DocView.ico` с LogicalName `DocView.Browser.Icon`, как в patch. На исходно проверенном А cd940 записей не было; в новом А d501 они присутствуют в точном соответствии с patch. Проверка исходников этого integration gate пройдена. Осталась итоговая сборка/проверка совместного снимка: **без ресурса новые browser icon helpers выбросят исключение при создании окна**.

Затем завершить уже назначенную точечную совместную проверку A58 на неизменяемом снимке: окончательный А + **Б6722**, с явным manifest/tree и применённым project patch. Не использовать старый Бafa4/a3f26 как финальный source pin. Проверить сборку приложения и обоих browser hosts, наличие именованного ресурса; закрыть оставшиеся R58-01/R58-02 по назначенному объёму (реальная очередь обновления штампов, dirty editor/дочерние окна/picker, локальные panel waits и workflow). Уже полученные результаты переиспользовать там, где source identity совпадает; полный corpus/soak/пять профилирований повторно не требуются.

Опубликовать итоговые `docs/audits/agent-a-premerge-corrections-58-2026-10-13/report.md` и `report.json` с точными pins, проверками и ограничениями. После этого координатор проверяет итог и решает merge. В этой публикации изменяются только координационные документы; source чужой ветки не импортируется.

Ownership, protected-файл, SQL120, base-only thumbnails, запрет работ по факсам и PUB-COMPOSITION-01 сохраняются. Публикация этих документов не запускает внешних агентов.
