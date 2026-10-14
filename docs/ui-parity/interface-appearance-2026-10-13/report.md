# Общее оформление WPF и локальная настройка

13.10.2026. Локальная ветка `experiment/wpf-visual-refresh-2026-10-13`, продолжение принятого прототипа `75ae294b`. Ветка без upstream, push не выполнялся.

## Результат

Единое оформление Legacy / Light / Dark подключено на уровне приложения ко всем WPF-окнам. Общие стили охватывают меню, кнопки, поля, списки, таблицы, деревья, календарь, чекбоксы и переключатели. В формах поиска, справочниках, свойствах, сохранении, сообщениях, просмотре и редакторе явные декоративные цвета заменены общей палитрой. Современные варианты используют Segoe UI, тонкие границы, скругления и короткие переходы кнопок. Все упакованные командные иконки имеют соответствующие векторные изображения; Legacy сохраняет исходные иконки.

Компоновка панелей, порядок команд, размеры миниатюр и виртуализация сохранены. Для компактных строк 17–24 DIP уменьшены шаблоны переключателей и минимальные размеры календаря: стандартная Fluent-геометрия обрезала их. Окно дополнительных настроек расширено по высоте под новый параметр и прокручиваемое содержимое.

Пункт **Настройки → Дополнительно → Вариант интерфейса** содержит Legacy, Light, Dark. Выбор сохраняется по OK. Отмена не записывает его; «По умолчанию» выбирает Legacy. Выбор оформления доступен и без модели SQL-настроек оператора. Подписи добавлены в русский/английский/эстонский каталог.

Изменение применяется **при следующем запуске**, о чём есть подпись в окне. При испытании живой замены Legacy → Fluent после использования Calendar popup воспроизведён `NullReferenceException` в `StyleHelper.ProcessInstanceValue`, через `ThemeManager.OnApplicationThemeChanged`. Поэтому готовая реализация устанавливает семейство шаблонов только до создания окон. Сохранение настройки не заменяет ресурсы текущих документов и не закрывает приложение.

## Хранение

`UserInterface.Variant` в `appsettings.json` рядом с запускаемым `DocView.exe`:

```json
"UserInterface": {
  "Variant": "Legacy"
}
```

Исходный `src/DocView.Presentation.Wpf/appsettings.json` также содержит Legacy. Неизвестное/отсутствующее значение даёт Legacy. Запись сохраняет остальные JSON-свойства, использует временный файл в том же каталоге, flush и атомарную замену. Повреждённый, недоступный или превышающий 64 KiB файл не перезаписывается; окно показывает ошибку. Форматирование JSON и комментарии при сохранении могут измениться. Значение не пишется в SQL, реестр или профиль оператора.

Сохранён вспомогательный `DOCVIEW_VISUAL_THEME` для изолированных демонстрационных запусков; обычный запуск использует файл. Переменная не устанавливается глобально.

При проверке сборки исправлена существующая ошибка `NameDocViewBuildAppHost`: изменение метаданных `None` внутри target теперь ограничено именно apphost. До исправления `appsettings.json` получал `TargetPath=DocView.exe`; после — собственное имя. Проверены оба фактических MSBuild item и выходные файлы.

## Проверка

- Сборка WPF с обычными helper-проектами в отдельную папку `artifacts/visual-interface/`: успешно, 0 ошибок / 0 предупреждений в финальном прогоне. Это локальная Debug Managed сборка, не дистрибутив и не изменение профиля поставки.
- 34 focused tests: `InterfaceAppearanceSettingsTests`, `WorkflowSettingsOwnershipTests`, `OperatorLanguageTests`, `WorkflowPreferenceTests` — PASS.
- Отдельные запуски реальных WPF-окон с Legacy, Light, Dark из тестового appsettings — PASS. Главное окно, LookupWindow, настройки, дополнительное окно, текстовый/свободный/числовой поиск, выбор формата и интервал дат. Данные синтетические, SQL не используется.
- Probe проверяет навигацию страницы, выделение документа/справочника, виртуализацию, размеры главных областей, соответствие векторных иконок, UI Automation для checkbox/radio и открытие календаря. Проверяются запись всех трёх вариантов, повторное открытие настроек, Cancel/Defaults, сохранение остальных JSON-полей и отказ при блокировке файла. Открытые окна и введённый текст сохраняются.
- Результаты: [Legacy](evidence/result-legacy.json), [Light](evidence/result-light.json), [Dark](evidence/result-dark.json). Снимки в той же папке: `main-*`, `lookup-*`, `settings-*`, `search-*`. Это клиентские области окон при 100% DPI.

Повторяемый прогон:

```powershell
dotnet build tools/validation/visual-refresh/VisualRefresh.Probe.csproj -p:DocViewSkipPublishedWorkers=true -p:DocViewStandOutputPath=C:/docView_migration/docview_2nd_agent/artifacts/visual-interface/
dotnet tools/validation/visual-refresh/bin/tiff/Managed/Debug/net10.0-windows/VisualRefresh.Probe.dll docs/ui-parity/interface-appearance-2026-10-13/evidence legacy
dotnet tools/validation/visual-refresh/bin/tiff/Managed/Debug/net10.0-windows/VisualRefresh.Probe.dll docs/ui-parity/interface-appearance-2026-10-13/evidence light
dotnet tools/validation/visual-refresh/bin/tiff/Managed/Debug/net10.0-windows/VisualRefresh.Probe.dll docs/ui-parity/interface-appearance-2026-10-13/evidence dark
```

Это проверка оформления и локального выбора; не полный GUI/soak, production SQL acceptance или проверка всех бизнес-сценариев. Каждый диалог приложения отдельно не проходился. HTML электронных форм, нативные системные диалоги, пиксели документов, печать и аннотации не перекрашиваются. Protected host не читался и не изменялся; существующая `experiments/` сохранена. Ранее открытая пользователем демоверсия не закрывалась.
