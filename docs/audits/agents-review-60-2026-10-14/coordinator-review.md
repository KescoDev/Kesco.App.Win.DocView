# Review60 — оба отчёта, 14.10.2026

Проверены А HEAD 9fa9f3701a0455b5e949853955e3104acff4ebb2 (product c4c0b6a55632329e9f77c097f0242fc752c69e4f; final helper 3f287ab6032c4feb931c5444a189d2d926d20745) и Б HEAD 52ef08faeb5e6a42c641a92a8834e6f955812e30 (menu source/helper e564d79665e638cc9fc570f654ae20bdbd3d9c7c; x86 delivery a7edd2061658dfda06d8e97cc48be99c59a68a1a).
Координатор проверил исходные изменения и опубликованные свидетельства. Windows build/GUI здесь повторно не запускались. Product merge НЕ выполнен.

## А — предыдущие замечания закрыты в проверенном объёме
- R60-A01: обычная навигация больше не отменяет eager discovery; корневая identity установлена заранее, переключение в архив снимает прежний файловый selection. Source replacement/shutdown по-прежнему отменяют старое чтение.
- R60-A02: LRU хранит каноническую миниатюру, производные повороты не становятся новой исходной картинкой. При отсутствии canonical допустимо одно декодирование только целевой страницы. Четыре поворота после eviction проверены на полноразмерных TIFF/PDF thumbnails со stored rotations 0..3.
- R60-A03: timeout текущей папки не оставляет чужие строки/action target; отказ unsaved guard восстанавливает прежнюю папку/дерево, поздняя отмена не очищает новый результат.
- review-after.json: Managed 115/115 и Native 115/115, без failed/skipped; по 55 checks Legacy/Light/Dark, штатный exit/cleanup. Это actual WPF с синтетическими источниками, HardwareInput=false, ProductionSql/ProductionUnc=false. Не выдавать за production/hardware acceptance.

## Б — результат частичный
B60-02: принимается узкий compatibility результат по отчёту: пользователь подтвердил исчезновение исходного сбоя с x86 LegacyHost. Разбор дампа связывает crash с pointer-size interop Silver4JS/Silverlight в x64; это не доказательство неисправности SignalR transport. Browser project сохраняет default x64, добавляет валидируемый x86 вариант; основной DocView/ImagingWorker остаются x64. Упомянутая поставка собрана до menu commit. Полную приёмку всех электронных форм этим не объявляем.

B60-01 OPEN: в LegacyListMenu60 есть описания, но resolver намеренно пропускает отсутствующие операции. Документированы незавершённые child/answer forms, HTTP/custom clipboard, membership/multi AddToWork, file Open/Properties, linked/similar/loop/picker/header integration и точные условия доступности. Это не полное выполнение требования пользователя.
Три handoff patch существуют, но в текущую А не применены. Combined evidence Б проверяет его base с patches, а не актуальный совместный A+B source. 21 menu check на тему и 5 policy tests полезны, однако не закрывают отсутствующие команды/host routes. Keyboard adapter также требует проверки реального ввода/фокуса; не заменять её прямым вызовом private метода.

## Границы
Protected blob в обеих ветках и integration совпадает с abf9a00dd0f61be53ee2f8530d805368d6b83e76; содержимое не читалось. Просмотренные продуктовые изменения А/Б разнесены по ownership. Факсы paused; SQL0 page/focus/rotation, central120, base-only thumbnails, cancel fix59 и прочие постоянные правила сохраняются.

Продолжение: [распределённые исправления/завершение60](../../tasks/agents-menu-completion-60-2026-10-14.md). Новые ветки не нужны.
