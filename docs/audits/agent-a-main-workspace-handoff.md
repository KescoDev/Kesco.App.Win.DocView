# A-DEV-03 — главный workspace, handoff исполнителя

Ветка `codex/agent-a-development`; [задание координатора](../tasks/agent-a-main-workspace-completion.md).
База `0bc2f64bcd0a09b15d8fada1c49af8126b9d62da`; initial implementation
`82b9f43`. Full-suite / connected-GUI tested source:
**`71803e4ee650ec502c5cfc528a355b6eef673b91`**.
Final candidate: **`6dd77499e052091cad5fe252cca82b6c6b43beef`**. После полного
набора добавлены только MinHeight160 для document row и BoundsOnly ветка собственного
GUI script. На final candidate выполнен отдельный затронутый GUI-сценарий;
полный набор на этом SHA повторно не запускался.
Report SHA фиксируется отдельной publication записью после docs-only commit,
не подставляется вымышленный самоописывающий hash. Это executor submission,
не coordinator acceptance/integration или разрешение начать B14.

## Пользовательский результат и границы

В общем окне работают переходы Work → Catalog → Found, текущая карточка и
готовые команды просмотра; new-window/menu/keyboard и Properties menu/toolbar
используют единые portable commands. Компактные page/rotation/zoom/variant/copy
controls, window-local lazy thumbnail toggle, существующие signatures/inline
editor сохранены. Сообщения имеют исходную двухколоночную структуру, compact
paging/counter и pixel scrolling. Busy/cancel/status остаются у прежних owners.

Пять splitters меняют явные нужные tracks и сохраняют их после arrange. Ручной
профиль переживает hidden messages и reopen. Temporary viewport fitting
уменьшает fixed panels в minimum и возвращает выбранные пользователем размеры
при maximize; оно не перезаписывает manual intent. DIV-052 default maximized и
25/75 сохранён. Startup — один awaited/cancelled Task с readiness admission;
закрытие наблюдает завершение startup и child owners.

Все 42 B-reserved views и public metadata contracts, shared LegacyParityVisuals,
Persistence/DataAccess, SQL writes/RPC/schema, seven output roots Б неизменны.
Взяты только exact five blobs, перенесённые координатором; whole B branch и
screenshots не импортировались. NewWindow artwork — собственный WPF vector;
остальные existing trusted PNG assets. Ни XAML/WinForms/GDI/legacy resource loader,
ни новых библиотек/лицензий. Непринадлежащий задаче untracked
`DocumentEditingHostService.cs` сохранён и не staged.

Native main save/scan/print/export, ordinary native replacement/capture, полная
conversation surface, B14/browser production и full-page cache activation не
включены. Незавершённые server/hardware capabilities по-прежнему не имитируются
enabled кнопками. B13.01/B13.02 остаются InProgress.

## Статусы замечаний

| Область | Фактически проверено | Остаток |
| --- | --- | --- |
| S01 | Компактные существующие commands/variants/thumbnails; demo page/rotate/zoom/copy; native SQL signatures и clean editor вход/выход | SOURCE_REFERENCE_ONLY; conversation current contract отсутствует; production fidelity не заявлена |
| S02 | Messages0/1/2/hidden, paging, sender/date/body cells, scrollable minimum, saved extents | Длинный body требует pixel scrolling; matched legacy/runtime/higher DPI не проверены |
| S03 | Ready toolbar/menu/key commands, actual child window, cleared/dialog predicates, status/cancel | Native unavailable groups явно остаются disabled/закрытыми |
| S04 | Native normal1032×530 → minimum720×430 → maximize2576×1408 → restore720×430; current page и manual profile сохранены | Historical repeat-maximize failure OPEN / NOT REPRODUCED; cause не установлена, monitor context другой |
| S05 | All five native drags реально меняют dimensions; manual fraction/heights/widths, hidden retention, fit/maximize/reopen | Продуктовая причина PreviousAndNext/hidden track исправлена; не general visual acceptance |
| F06 | Owner SharedAccess open/cancel/reopen, delegated denial; Work/Catalog/Found coherent current selection | Original intermittent failure после семи membership steps и cold startup OPEN / NOT REPRODUCED; green route не закрывает flakiness |
| Properties stand guard | Exact original readonly guard ADMITTED; menu/toolbar, cancel/reopen, retained selection; document125 unchanged; no reseed/credential change | Previous guard0 not reproduced; metadata views остаются у Б |

S04: native Normal дожидается перед Resize, затем наблюдаются actual IsZoomed и
bounds, без ослабления numeric assertion/попыток до случайного PASS. Отдельный
SC_MAXIMIZE fallback в diagnostic не потребовался. Это не доказательство, что
ожидание было причиной старого B refusal: там отказывал и caption button.
Initializing admission исправляет source readiness hole, но не объявляется
подтверждённым root cause F06/cold IPC failure.

## Валидация и первые failures

[Подробные команды, причины и evidence](../features/agent-a-main-workspace-validation.md).
Focused format/verify, exact-source Release build: 0 warnings/errors, 6.45 s.
Шесть новых regression/state cases; final targeted **50/50**, native0, 6.46 s.
Один final full unfiltered SQL/save gate `workspace-full-final-1`: **2141/2141
PASS**, 0 failures/skips/not-executed, actual native0 / NormalExit=true,
769.41 s, на source71803e4. Discovery2115 и distinct TRX IDs2115; три deferred
theory definitions развёрнуты в10/7/12 cases, добавляя26 к discovery. Discovery
display names имеют2102 unique strings из-за повторяющихся существующих подписей;
это не пропуски. Шесть новых workspace facts выполнены ровно по одному разу.

Final `workspace-connected-final-2`: PASS, native root exits `[0,0]`, 126.2 s.
Два launches одного связного сценария, не сумма всех повторяемых checkpoint labels.
Manual navigation638→758, tree183→228, list body46→126, side160→270,
bottom body102→172; persisted fraction .29702194357366773, tree228/list144/
side270/bottom190. Minimum messages0/1/2 также проверены внутри того же cycle.

Final `workspace-properties-final-2`: PASS, root0/decoder0, 35.0 s.
Native PDF, signature list, clean inline editor, actual authorized property
factory и source-shaped menu/toolbar routing. Diagnostic queries readonly,
document125 сравнен целиком before/after. Screenshot menu содержит асинхронную
загрузку лиц; reopened toolbar checkpoint уже показывает существующих двух лиц.
Это не полная приёмка metadata UI Б и не новый schema/fixture контракт.

Final `workspace-bounds-final-1` на6dd7749: **PASS**, native root0. Source-аудит
после full выявил отсутствие live MinHeight у document row, хотя viewport fitter
резервировал160 DIP. Узкая правка согласует эти ограничения. Реальный drag
dy=-1106 изменил bottom body102→1114; image viewport остался ненулевым, controls
видимы. Затем native minimum720×430 и close сохранили manual bottom1132.04,
не временный уменьшенный размер. Оба final screenshots просмотрены. Это
отдельная проверка после узкой правки, не часть первоначального full PASS.

Первые четыре failed GUI receipts сохранены: screen→HWND coordinate mismatch;
wrong assumption о предзаполненном Found; non-existent DockPanel UIA peer;
центрированный counter вместо полного pager extent. Исправлены конкретные
механизмы input/наблюдения/подготовки, прежние tolerance и shared driver/deadlines
не ослаблялись. Product screenshot fixes: variant caption height и temporary
viewport fitting. Неуспешные receipt не заменены успешными и не входят в PASS.

Legacy readonly HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`, ImageEditor
`8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2`. CP1251 sources и actual final
screenshots просмотрены; matched executable отсутствует: SOURCE_REFERENCE_ONLY.
Raw evidence/PNG/TRX/fingerprints private TEMP, не Git/integration assets.

## Публикация и release

Между71803e4 и6dd7749 ровно два изменённых source paths: WPF layout и own GUI
script; Core/Domain/Application/Persistence и test sources не менялись. Rebuild
изменил fingerprints ряда managed binaries, byte-identical artifacts не заявлены;
оба private manifests сохранены. Повтор full после этой узкой UI правки не
требуется по cadence задания; BoundsOnly проверяет затронутый сценарий.
После final candidate следующие изменения docs-only. Release проверен
2026-10-06T19:29:11Z: DocView/testhost процессов0, архив140/140 файлов с
неизменным составом и SHA256, документ125 unchanged по SQL GUI receipt. Stand
не reseed/перенастроен; temporary display profiles принадлежат GUI artifacts.
Разработка и диагностика примерно18:04–19:08UTC с перерывами на проверки;
чистое coding time не измерялось. Final targeted6.46 s, connected126.2 s,
Properties35.0 s и full769.41 s имеют отдельные receipts, не суммируются с
предварительными запусками. Один ordinary push только own branch,
remote HEAD сверяется. Ни tags/force/history rewrite/submodule split/integration
merge, ни coordinator review/state edits не выполняются. После report push —
ожидание review и опрос своей ветки раз в пять минут; во время задания опроса нет.
