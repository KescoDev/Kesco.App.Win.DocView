# Agent B — START HERE

**ACTIVE: B-COMPLETE-1314 — завершить B13–B14.** Рабочая ветка `codex/agent-b-b13-b14-completion-2026-10-08`. Это актуальное назначение вместо прежнего WAIT/merge-validation и старых пакетов.

1. Сохранить local/untracked и пользовательский DocumentEditingHostService.cs; получить свою новую ветку по [общему порядку](../../tasks/post-validation-b13-b18-rotation-2026-10-08.md). В старую ветку больше не push.
2. Прочитать [полное задание](../../tasks/agent-b-b13-b14-completion-2026-10-08.md), [ownership revision19](../../tasks/development-ui-ownership.md) и AGENTS.md. Общая source/docs база `832a782fad2603dc630c58248a2b74afca669b0f`, product `614c811`; новый общий coordinator commit меняет только задания.
3. Выполнить весь доступный пакет и исправления за один проход, без остановок после подпунктов; честно отделить внешние gates. Native SQL/master save обязателен; simulator только для demo/tests. После final A handoff merge его exact новый SHA в своей ветке и выполнить shared wiring/affected seam checks.
4. Общий стенд первым использует Б; GUI/SQL/archive/build/diagnostics строго последовательно, передача STAND_RELEASED. Guard438ee53/cache OFF/schema checks OFF; без full suite/performance rerun.
5. Handoff и обычный push только `HEAD:refs/heads/codex/agent-b-b13-b14-completion-2026-10-08`; затем ждать review. Integration/main/чужую ветку не менять, старые refs не удалять.
