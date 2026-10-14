# Review A60 — 14.10.2026

Решение: **CHANGES_REQUESTED**, merge не выполнен. Проверен HEAD **c5d308464b6038ff9e1d3386185248d88899c51a**, product/helper **83ebb9266d6c0955149f2a9af635833701fb4336**, product tree **1cb4c7c869b75d277f0f82ebdce939245c24013e**. Integration **7b719d3683c1cc0ccf42d8e7f5c2c042177b4a8c**. B observed **8e23ee2a9a660f5c8d307b47cfefb0347f325187**, только проверка пересечений, не приёмка B60.

## Что подтверждено
А исправил command interception настроенного Scanner node, добавил startup discovery, раздельный source kind, latest folder selection, page-local thumbnail offsets и row selection helper. Есть целевые tests/probe в Git. По report.json: 106/106 Managed и Native; 35 GUI checks для Legacy/Light/Dark, 0 active database operations на shutdown. Это результаты агента: координатор Windows/WPF/.NET прогоны не выполнял. Подробные TRX/скриншоты находятся по локальным TEMP путям в отчёте, не приложены отдельными evidence файлами в Git; хеши не заменяют чтение этих файлов.

По source review три незакрытых случая. Их не следует выдавать за runtime воспроизведение координатором.

## R60-A01 — обычная навигация отменяет eager Scanner discovery (P1)
Файлы: MainWindow.Startup.cs, MainWindow.cs, MainWindow.Scanner57.cs.
InitializeScannerFolders60Async начинает независимую загрузку, но ReadScannerAsync сохраняет её CTS в том же scannerReadCancellation. SelectedItemChanged вызывает scannerReadCancellation.Cancel при выборе LocalFileNavigationNode, Work/Shared/Search/Catalog nodes. Если пользователь переключается пока дерево сканера читается, первоначальное перечисление текущего root отменяется. Catch в ReadScannerAsync оставляет «Перечисление отменено; используйте Обновить», snapshot не устанавливается. Сам выбор настроенного Scanner root открывает файлы, но не возобновляет пропущенное перечисление. Таким образом обычная работа пользователя оставляет пустое/неполное дерево до F5; это нарушает требование загрузить вложенные папки заранее, независимо от раскрытия.

Отделить lifetime directory discovery от selection/file-load cancellation. Не блокировать главное дерево до окончания discovery. Shutdown, явная смена настроенных sources и superseding refresh должны отменять/дожидаться старой загрузки. Проверка: удержать чтение root/subtree после разрешения paths, переключиться в Work/Found/другой каталог и обратно, затем завершить чтение; все каталоги появляются без F5 и без подмены выбранного списка.

## R60-A02 — четыре поворота после LRU eviction теряют размер и качество (P2)
Файлы: ThumbnailRasterRotation60.cs, ViewportThumbnailViewModel.cs (TryCachedFrame и realized fallback).
При отсутствующем stored-orientation raster исходником становится уже уменьшенный повёрнутый кадр. Rotate вписывает его в240×320. Для исходного240×320, вытесненного из64-entry LRU, но удерживаемого видимой строкой, первый поворот даёт240×180. Сохранённого исходного raster больше нет. Последующие углы берутся из производных кадров: при возврате к углу0 получается180×240, а не240×320. Это арифметическое следствие текущего scale/map и cache fallback; не скриншотный тест координатора. Existing RealizedThumbnailSurvivingLruEvictionRotatesWithoutDecode использует2×3 и один поворот, поэтому не обнаруживает уменьшение.

Хранить/восстанавливать canonical base source для всех углов без накопления resampling. Не снимать memory/entry limits и не перечитывать все миниатюры. Предпочтительно использовать удержанный исходный raster; если его действительно нет, допустим обоснованный decode только целевой страницы, без SQL. 0 SQL не означает запрет необходимого file decode. Размер/качество после полного оборота и inverse rotation должны возвращаться к canonical rendition. Проверить240×320 и несимметричный landscape, четыре поворота и right→left после eviction, сравнить размеры и пиксели исходной ориентации; соседи остаются теми же объектами.

## R60-A03 — таймаут нового каталога оставляет старые файлы при новом tree selection (P1)
Файл: MainWindow.FileFolders.cs; RunAsync в MainWindow.cs.
OpenExternalDirectoryCoreAsync имеет40s cancellation и сохраняет предыдущий externalFolder до успешного PrepareLocalFolderAsync. SelectExternalDirectoryAsync поглощает OperationCanceledException только при новой selection revision/shutdown, а catch для отображения недоступной папки явно исключает OCE. Поэтому timeout актуального выбора проходит в RunAsync, где ShowInteractionFailure меняет только Error; старый externalFolder/rows остаётся. Tree selection уже принадлежит новому каталогу. По исходникам это воспроизводимый путь несогласованного target/context; runtime тест ещё нужен.

Разделить superseded/shutdown cancellation и timeout актуального owner. При timeout показать понятную ошибку именно выбранного каталога, убрать/заблокировать чужие старые строки и команды либо явно восстановить прежнюю selection с полностью согласованным контекстом. Не терять несохранённое редактирование и не обходить navigation guard. Поздний старый результат не может очистить новый успешный выбор. Повторить для первичного открытия и F5 refresh.

## Row selection и взаимодействие с Б
A60-03 принимается в объёме рассмотренного кода и agent probe; отдельного доказанного блокера здесь не установлено. Mouse modifier paths не равны reflection-вызовам private Select в probe: при combined menu validation сохранить проверку настоящего routed/native Ctrl/Shift и правого клика/Shift+F10, double-click; не заявлять весь hardware input проверенным.
Текущее множество изменённых product paths А и Б не пересекается. B menu hooks ещё не поставлены; их итоговая интеграционная приёмка впереди. SignalR остаётся областью Б, не новая задача А.

## Продолжение
А ACTIVE только по [исправлениям review60](../../tasks/agent-a-review-fixes-60-2026-10-14.md) в прежней ветке. Б продолжает прежний scope, shared file ownership без изменений.
Protected host metadata abf9a00dd0f61be53ee2f8530d805368d6b83e76 неизменна; содержимое не читалось. Факсы/SQL120/base-only/pageSQL0/cancellation59/SingleInstance/профиль поставки сохраняются.
