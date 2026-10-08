# Agent A — START HERE

**ACTIVE: MERGE-VAL-04 по поручению 08.10.2026 12:38 МСК.**
Получить актуальное [задание](../../tasks/agent-a-merge-validation-2026-10-08.md) из `codex/docview-rewrite`. Exact tested product `614c81105544afcc5e0be3f496d1f9fed5e5cac0`, tree `8424a63bb255b9d0f075b7df1c7ddfff763a9b6f`; отдельный detached worktree, без новой ветки. Проверить изменения merge и прямые стыки, actual desktop recovery, native TIFF/PDF, B13–B18 composition и точечную [новую SQL baseline](../../tasks/local-master-stand-baseline-2026-10-08.md). Без FullTests/full benchmark/автоматической установки.

Product/Guard/SQL definitions read-only; shared stand сейчас у А. Б ждёт. Исторический audit performance сохраняется, production optimization не назначена. Сохранить local/untracked/пользовательский DocumentEditingHostService.cs.

Отчёты `docs/audits/merge-validation-2026-10-08/agent-a-merged-validation.md/.json` опубликовать обычным push только в существующую `codex/agent-a-b15-b18`, не в integration. Полное тестирование = результаты всех выбранных проверок или конкретные BLOCKED; не подменять FAIL успехом. После handoff ждать координатора: он создаст две новые ветки и completion tasks по [переходу](../../tasks/post-validation-b13-b18-rotation-2026-10-08.md). Не начинать B15–B18 completion сейчас.
