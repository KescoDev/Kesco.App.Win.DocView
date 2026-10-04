# B12 — переносимые масштаб и координаты viewport

Дополнение [редактора](document-editing-assignment.md) до реализации.
Проверены CP1251 source: `PageModel.GetDrawSize/GetDrawSizeForPage` 477–543,
`DisplayTypes/DrawSizeTypeScaleDisplay`, `States/PageViewState`,
`DocumentImageEditorControl.ZoomIn/ZoomOut` 2684–2705,
`Tools/DisplayTools.GetPhysicalDisplaySize`.

Legacy: custom scale от original raster dimensions; PDF использует свой source
pixel grid; fit width/height/window сохраняет raw-pixel aspect, physical size
учитывает независимые DPI X/Y. Стандартные zoom 10/25/33/50/75/100/200/500%,
кнопки ×1.1 и /1.1; upper scale 100 (10000%). В SavePageView режиме remember
page zoom/shift, initial FitToWidth. Physical monitor size поступает из GDI
GetDeviceCaps, и Graphics/HDC в этом helper не освобождаются.

## Контракт до кода

Pure `EditorDisplayGeometry` в Core принимает captured EditingPage, режим/scale
и explicit view metrics. Эти metrics — logical viewport width/height, measured
device pixels per view unit и optional OS-reported physical pixels/inch по осям.
Никаких WPF/WinForms/GDI/shared native API, DI hardware assumption или IO.

Output: native post-crop/post-D4 geometry, logical display size, bounded renderer
caps и pure двустороннее view↔displayed-native mapping. Pointer coordinates
переводятся независимо по X/Y; clipping/selection inverse остаются в имеющихся
Core/Domain. Fit/custom повторяют source raster aspect; PDF natural source size
берётся из existing full-source legacy grid, с crop fraction и rotation once.
Physical mode использует истинные source DPI/72-point PDF и explicit monitor
density, не угадывает 96/300 DPI. Unknown density объясняется безопасным отказом;
конкретный Windows metadata adapter реализуется в visual phase с ownership.

Renderer demand caps ограничены PageProtocol dimension и 4M pixels, независимо
от logical zoom. Это bounded whole-page rendition, не новый native viewport tile
renderer и не обещание полной исходной детализации при любом zoom. Displayed
frame/current source crop/output геометрия различаются; UI не сохраняет raster
preview вместо original document и не включает full-page cache.

Zoom state и per-page remembered offset/mode принадлежат portable ViewModel,
а не Domain dirty/history. Dictionary only visited pages, bounded существующим
100000-page graph limit; no pixels/strings/resources. Presets и mode change
обрабатываются событиями; View сообщает actual scroll offsets, не реализует
бизнес-/imaging-логику в mouse handlers. Zoom around centre вычисляется из layout
и recorded offsets; source metadata остаётся неизменной.

[DIV-115](../legacy-divergences.md#div-115--безопасная-граница-экранного-масштаба-редактора)
устанавливает нижнюю границу 1% вместо source underflow/zero draw size и отказывает
physical mode при недостоверных/отсутствующих source/monitor facts. Max 10000%
сохранён; conventional nonphysical scale не именуется calibrated physical size.

## Приёмка после всей B12 logic/visual

Fit/custom/physical, independent DPI, cropped/rotated/flipped PDF grid, bounded
render caps, round-trip pointer/overlay mapping, unknown density, zoom limits,
per-page view retention and centre anchor, changed graph/empty page, GUI zoom/
scroll/fragment/notes under finite supervisor. Pixel quality at high zoom and
large-page latency измеряются отдельно; compile/existing regressions не parity.

## Промежуточный статус 04.10.2026

Pure geometry/XY mapping/render caps и portable display mode/scale/centre zoom/
remembered per-page scroll реализованы. Visits хранит только metadata текущих
graph identities; удалённые undo-import IDs очищаются, disposal освобождает cache.
Unknown physical density не подставляется. WPF metrics и conservative Windows
metadata adapter подключены; новые scale/coordinate/retention/monitor/GUI проверки
и измерение на физическом мониторе остаются впереди.
Focused format/verify и Release build: 0 warnings/errors; 4 existing ArchitectureTests
PASS (20 ms). Это не подтверждение физической калибровки, image fidelity или
high-zoom native detail/performance.

## Уточнение Windows metadata adapter

WPF logical viewport/DPI measurements подключены. Positive GDI caps нельзя автоматически объявлять физическим
измерением. Microsoft документирует, что WDDM GetDeviceCaps может вычислять
размер/DPI из фиксированных предположений; это нарушило бы DIV-115.
[GetDeviceCaps remarks](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/nf-wingdi-getdevicecaps).
MDT_RAW_DPI тоже зависит от DPI-awareness и имеет ограничения для per-monitor
aware caller; требуется отдельная проверка metadata route, не подстановка
GetDpiForWindow/logical scaling. [Windows DPI contract](https://learn.microsoft.com/en-us/windows/win32/api/shellscalingapi/ne-shellscalingapi-monitor_dpi_type).
Пока monitor density unknown, physical command не доступна; fit/custom/zoom
используют реальные WPF layout metrics. Это не завершение physical parity.

## Задание адаптера монитора перед реализацией

Выбран небольшой Windows adapter в Infrastructure без новой библиотеки/SDK target.
Application port принимает только прямоугольник viewport в device pixels; HWND,
WPF и имена устройств не входят в переносимый контракт. EnumDisplayDevices с
EDD_GET_DEVICE_INTERFACE_NAME связывает выбранный GDI monitor с точным PnP
instance. Чтение только HKLM Enum/DISPLAY этого instance, binary EDID <=32 KiB,
никаких записей/драйверов/обхода дерева реестра.

Консервативный decoder допускает digital EDID 1.3/1.4 с правильными header,
checksum, PnP manufacturer/product identity и preferred detailed timing. Берёт
миллиметры именно этого timing; centimetre summary служит cross-check, не заменой.
Current mode обязан совпасть с preferred pixel geometry с учётом monitor rotation.
Zero/неправдоподобные размеры, interlace/borders, EDID override, virtual/remote/
mirroring, несколько monitor bindings, viewport через границу мониторов и
неоднозначный mode дают unknown. DisplayID-only и ненативный mode пока также
unknown. Это сведения производителя, не ручная физическая калибровка.

WPF View владеет capacity-one latest queue/единственным consumer. Loaded,
viewport resize, перемещение/DPI окна и WM_DISPLAYCHANGE — producers, без polling.
При изменении viewport старые physical facts удаляются немедленно; поздний result
проверяет generation. Вызовы Win32/registry выполняются вне UI последовательно,
с cooperative cancellation между вызовами и 3-second deadline. Синхронный вызов
драйвера не может быть принудительно прерван этим token: consumer наблюдается и
drain ожидает реального возврата, GUI supervisor отдельно ограничивает сценарий.
Close снимает hooks/events, отменяет и дожидается consumer. Нет GDI/GDI+ handle,
полного bitmap, document mutation, новых full-page caches или имени/serial в логах.

Первичные контракты: [EnumDisplayDevices](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-enumdisplaydevicesw),
[DEVMODE](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-devmodew),
[EDID overrides](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/overriding-monitor-edids).
EDID byte layout проверен по [DRM EDID definitions](https://github.com/torvalds/linux/blob/master/include/drm/drm_edid.h);
реализация новая, код/комментарии проекта не копируются.

Приёмка после visual: invalid checksum/version/identity/size/preferred timing,
rotation axes/native-mode mismatch, bounds/clone/remote/override/late result,
cancel/close, два монитора с разными density. VM стенда может вернуть unknown;
это не подтверждает physical parity на реальном мониторе.

Адаптер подключён 04.10.2026. Focused format/verify, Release solution build
(0 warnings/errors, 11.46 s), четыре существующих ArchitectureTests (22 ms),
consistency 42 scenarios/21 areas проходят. Новые B12 metadata/physical/GUI тесты
ещё не написаны: они следуют после всей logic/visual согласно порядку этапа.
Производитель может сообщить неточные размеры; это не аппаратная аттестация
virtual display и не измерение линейкой. На неидентифицируемом virtual device
метаданные сами по себе не доказывают наличие реальной панели.
