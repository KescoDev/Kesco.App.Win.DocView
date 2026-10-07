# Pre-merge review А/Б — 07.10.2026

Результаты проверены по зафиксированным вершинам:
- А: `a0dc45fb5bd3745b615ab24d25960925e564a810`; correction source/tests `000c684eac015361b30826c38c152dfcedf0408f`.
- Б: `5e1e54a6effbdc1d1550bd01af5d3d2465b9f096`; final product `0407fa5f39f47eaf7d21ee50a175c48e2660e7f5`.
- Integration до подготовки: `b24003c74b19483adadc3cced2d36a66fd5c527b`.

## Решение по пакетам

**A06-R1/R2 CLOSED — source review.** OwnedWindowLifetime освобождает captured reference и обновляет owner при ошибках; сохраняется refresh intent. Main/FoundSearch наблюдают один DocumentWork completion вместо повторного Dispose/async-void Closed. OwnedChildWindowClosure подписан до Show, учитывает уже случившийся Closed, ожидает Finish и reconciliation. Проверены adapters и 11 новых deterministic regression cases. Product/test blobs итоговой ветки совпадают с source000c684. Исполнитель сообщил Release build0/0,47/47 focused PASS и3 synthetic connected checks/normal exit0/reusable stand. Координатор Windows/SQL/GUI не запускал; private TRX/GUI не переаттестованы. A-DEV-06 принят в source/executor-reported synthetic scope; прежний полный gate58ff295 на correction не переносится.

**B-UI-05 ACCEPTED — source + inspected SIMULATED_LAYOUT scope.** Проверены22 изменённых View и отдельный CompletedDialogVisuals: визуальные bounds, wrapping, tooltip и pixel-scroll; новых command handlers/DB/lifecycle changes в этом diff нет. Просмотрены12/12 before/after пары;24 PNG SHA256 проверены по pinned review-links. Ограничение длинных сообщений возвращает спискам и нижним командам место; review prompt имеет отдельную прокручиваемую область. SourceSearch сохраняет порядок команд, wrapped summary и pixel scrolling. Final product/test blobs совпадают с0407fa5.

Reported Б:124/124 portable PASS наffb42b0, неизменные portable sources после него; Release0/0 и12/12 detached-layout на final product0407fa5. Native baseline12/12 относится к BEFORE, не final after. Финальный native after, hover/popup/keyboard и настоящий повышенный DPI **не приняты**. Raw layout images не доказывают native placement/input; raster125/150/200 не доказывает native DPI. Matched legacy runtime остаётся открытым.

## Кандидат объединения

Трёхстороннее сопоставление полных recursive Git trees (truncated=false), не ограниченного300-file compare. I↔A ancestor b2932ba; I↔B ancestor b4f1ff8. Integration не имеет собственных source/test/tool изменений после I↔A ancestor. Сохранены обе ветки, все существующие gitlinks/.gitmodules.

Восемь source-пересечений разрешены точными A blobs после проверки B→A diff и ранее принятых transfers: ArchiveShellViewModel, MainWindow.cs/Layout, ContentSurface, MessagePane, SignaturesPane, PropertiesWindow, SearchDocumentPickerWindow. Три результата обычного merge-file уже равны A; остальные сохраняют последующие A функциональные дополнения поверх ранее переданного визуала Б. Точные hashes в manifest. Два historical task-document конфликта сохраняют integration wording. Все30 B whitelist Views и новый helper в кандидате побайтно равны final B. Все остальные src/tests совпадают с A. Immutable LegacyParityVisuals/CommandIcons совпали с whitelist hashes.

Из итогового дерева исключены **284 PNG** (272 Б +12 А), весь A desktop-evidence и два новых embedded B evidence bundles, всего306 paths. Исторические текстовые receipts без изображений оставлены; ссылки на исключённые Markdown targets закреплены на исходных SHA.162 переносимых текстовых docs проверены на embedded image payloads; не обнаружены. Product assets не удалены. История и единственные copies evidence в старых ветках сохранены; это исключение из дерева, не переписывание истории.

**BUILD/COMBINED RUNTIME NOT RUN.** По пункту5 действующего merge-and-branch-rotation плана А получает короткий MERGE-PRE-02 на точный candidate SHA: Release build, affected tests и закончить final native B after плюс changed owner/child smoke. Нет Windows/.NET runtime у координатора. Б переходит WAITING_FOR_MERGE, новых больших этапов нет. Блокировку допуска не обходить. До обязательной проверки кандидата integration product ref не обновлять. Candidate commit хранится отдельно и доступен через историю docs-only carrier в существующей A-ветке; новая рабочая ветка не создаётся.

После успешного review кандидата — publish merge в codex/docview-rewrite без force с проверкой fresh heads, затем **обязательно MERGE-VAL-02 на опубликованном integration SHA с полным текущим набором тестов**. Предварительная проверка это поручение пользователя не заменяет. Новые ветки/задания — лишь после post-merge SUCCESS и review.

Открытые ограничения: F06 (focus-dependent synthetic reproduction, без доказанного product fix), real catalog-worker cold-read, production/SQL2008R2/native/B14/browser/high-DPI/legacy-runtime. Их не объявлять закрытыми и не превращать в новый большой pre-merge backlog. Merge не является production acceptance.
