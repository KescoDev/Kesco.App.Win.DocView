# А — SQL-PAGE-ROTATION-59

Ветка **codex/agent-a-sql-59-2026-10-13**. Назначено пользователем13.10.2026 18:23 МСК. Статус **ACTIVE**; прежний WAIT_USER_SQL_TASK отменён. [Ownership](ownership-ui-sql-59-2026-10-13.md), [разбор trace_sql.xml](../audits/sql-page-navigation-59-2026-10-13/trace-review.md).

## A59-01 — выбор миниатюры: строго ноль SQL

**Данные, необходимые для отображения изображения, получать один раз при загрузке изображения. При выборе любой миниатюры НЕ выполняется НИ ОДИН SQL-запрос.** Это относится к показу большой выбранной страницы, а не только bitmap миниатюры/cache hit. Первая загрузка ещё не просмотренной страницы внутри уже загруженного изображения тоже не исключение.

Правило действует для mouse/keyboard/page-number/next/previous, main/child/picker и существующих viewer/editor read paths, TIFF/PDF и остальных поддерживаемых изображений. Декодирование файла/отрисовка по требованию допустимы; SQL в render/selection/rotation/zoom callback после загрузки snapshot не допустим. Не прятать запрос за фоновый task, prefetch, delayed timer, TTL или нажатие следующей клавиши.

### Пользовательская последовательность
1. Возврат фокуса DocView, выбран документ с одним изображением: слишком много запросов.
2. Первая миниатюра: запросов нет.
3. Вторая: запросов быть не должно (сейчас7).
4. Возврат фокуса кликом третьей: запросов быть не должно (сейчас7 display + ещё6 focus-related в временной группе).
5. Четвёртая: запросов быть не должно (сейчас7).

Трассировка содержит47 завершённых SQL-вызовов DocView:43 RPC и4 SQL batches; не считать два Event описания в Header вызовами. Пользовательские этапы сопоставлены временным группам, не отдельным UI-маркерам.

### Реализация
- Построить **snapshot данных отображения для открытого изображения**: metadata/revision, расположения копий, повороты всех страниц, сведения о штампах/подписях и байты/ресурсы, реально нужные для наложения на любую страницу. Не оставлять lazy stamp appearance SQL при первом переходе на новую страницу. Чтение при открытии может быть несколькими bounded пакетами, но без N+1 по страницам и дублирующих read-before/read-after в каждом consumer.
- Не загружать/не держать все декодированные полные страницы: metadata/artwork snapshot отделён от pixel cache. Ограничить память и lifetime; при крупных stamp assets допустим session-owned локальный spool/cache. Нельзя выполнить лишь часть подготовки и назвать изображение готовым, оставив скрытые DB reads по клику.
- Переиспользовать snapshot между viewer, thumbnail и подписью в пределах корректного origin/document/image/version. Формирование страницы использует готовые данные и file renderer. Никаких повторных ReadPageAsync/locations/signatures/stamp-page SQL из ordinary render.
- Отделить лёгкую read-only модель отображения штампов от тяжёлой модели подписи/удаления: полные property/persons/financial/capability XML snapshots не нужны на каждой странице. Write preflight/проверки полномочий перед настоящими изменениями не удалять и не заменять устаревшим display snapshot.
- Убрать лишние/повторные запросы при первичном открытии и возврате фокуса. Сам Activated/первый клик по уже выбранному объекту не основание перезагружать дерево/счётчики/list/details/image. Точные WPF правки передать Б, portable guard/cache — А. Не отменять настоящие queued change notifications.
- Повторное получение данных — явное Обновить, новый image/origin/session, подтверждённое изменение/снятие штампа/поворота или реальное уведомление об изменении. Invalidation имеет явную причину, coalescing и новую generation; не превращать её в SQL на каждой миниатюре. При ещё неготовом/ошибочном обновлении показать состояние, но не использовать click для тайного DB reload.
- Не показывать данные другого scope после позднего завершения. Сохранить отмену/cleanup, dirty navigation guard, stale-result rejection, восстановление после ошибки/потери файла и наблюдённого отзыва доступа. Новый указанный пользователем lifecycle отменяет старое обязательное per-page access/version/copies revalidation; запись по-прежнему reauthorizes в write path.
- Все фактические DB операции во время загрузки используют общий executor/SQL120 и локальный wait. Persistent web connections к этому lifecycle не относятся.

### Приёмка и доказательства
На реальном пути через composition/session/render, а не только fake thumbnail VM:
- Полностью загрузить изображение; зафиксировать счётчики центрального DB executor по операциям. Первая/повторная/ранее не просмотренная страница, 1→2→3→4→1, быстрая клавиатура, возврат фокуса кликом миниатюры: **delta SQL=0** для каждого действия.
- Проверить страницу со штампами, другую без них, metadata/artwork для ранее не просмотренной страницы; display слои остаются правильными. Миниатюры всё ещё base-only без наложенных аннотаций/штампов.
- Контролируемый quiet stand без внешних уведомлений: сценарий пользователя должен иметь ноль SQL после окончания загрузки. Отдельно показать реальные внешние notifications с собственным correlation/invalidation reason; не списывать вызванные кликом запросы на «фон».
- Первоначальная загрузка: before/after inventory количества, дублей/roundtrips, время и объём; не устранять SQL переносом всей БД в RAM. Число запросов не растёт линейно от количества страниц.
- Изменение подписи/файла/revision, явное обновление, смена документа/варианта, быстрые запросы и завершение не по порядку; один новый snapshot, без stale publish, сохранены position/selection.
- Сравнить доступные Managed/Native read pipelines без включения full-page cache; основное требование не зависит от decoder backend. Не повторять full corpus/пять мегапрогонов.

## A59-02 — поворот только выбранной страницы

При повороте страницы в main viewer меняется **только эта страница**, остальные страницы изображения сохраняют свою ориентацию. Проверить и исправить все существующие пути с общей моделью: main, child, picker, local/external/scanner preview и editor, где применима команда поворота одной страницы.

Source clue: `PreviewViewModel` имеет общий `requestedRotation/quarterTurns`; ChangePageAsync/GoToPageAsync передают этот угол следующей странице; RotateLeftAsync также использует общий угол. `VariantViewport` хранит одну Rotation для варианта. Не ограничиваться изменением кнопки: исправить область действия state.

- Локальное состояние поворота привязать к session/origin/document/image/revision/**page identity**, не к всему изображению/окну. Для editor с перестановкой страниц использовать stable page identity, чтобы угол не переехал на соседнюю страницу.
- Различать stored per-page rotation, текущий view-only offset и реальную editing operation. Не менять существующую семантику сохранения: view rotate не пишет БД/файл; editor single-page operation сохраняет только выбранную страницу и поддерживает undo/redo как прежде. Explicit «все страницы»/выделенный диапазон — отдельная команда, если уже существует, не случайный side effect.
- Возврат на повернутую страницу сохраняет её угол в текущей сессии; соседняя/другой вариант/другое изображение угол не наследуют. Четыре правых поворота дают исходное положение, left+right взаимно обратны.
- Overlay geometry, ROI/full view и cache keys учитывают угол конкретной страницы. Не инвалидировать/перезагружать все соседние thumbnails и не запускать SQL. File annotations/stamps в full display остаются корректно совмещены.
- Не регрессировать latest requested page/generation при быстром rotate→next→previous и запоздалом render. End-to-end navigation исправляет Б; общий VM/session код применяет только А по [ownership](ownership-ui-sql-59-2026-10-13.md).

Проверка минимум3 различимых страниц: rotate page2, page1/3 неизменны, возврат page2, left/right, новый variant, два окна, быстрая навигация, исходные stored rotations. Проверить настоящий UI targeted scenario в immutable combined snapshot с Б при необходимости; не заявлять «везде» по одному main screenshot.

## Организация и handoffs

Сначала опубликовать `docs/handoffs/agent-a-59/image-load-contract.md` (freeze API/lifecycle, page rotation и requested/published contract), чтобы Б продолжал UI независимо. Б владеет WPF, А не меняет его параллельно. Б передаёт exact patches в A-owned shared VMs; А интегрирует минимально, с указанием автора handoff. Если пересечение требует дополнительного физического файла — уточнение ownership у координатора, а не бесконтрольный cherry-pick.

Focused tests/build/целевой GUI разрешены для этих двух пунктов. Старый no-GUI postmerge58 не действует для A59. SQL2008R2-compatible query contracts, центральный timeout120/deadline frozen, cache/defaults/поставка без скрытых изменений. Не менять schema/DDL, production data, подписывание/сохранение ради ускорения просмотра.

Отчёт `docs/audits/agent-a-sql-page-rotation-59-2026-10-13/report.md` и `report.json`: exact pins/tree/helper manifest; две задачи по отдельности, до/после SQL inventory, **0-query assertions**, initial-load budget, per-page rotation evidence, совместимость с B59, ограничения/остатки. Реальные trace/user IDs/tokens в Git не помещать, только обезличенную техническую сводку/синтетические fixtures.

После отчёта ждать review. Обычный push только своей ветки. Protected host не читать/не менять; no force/reset/clean/rebase, факсы paused, чужая/untracked работа сохранена.
