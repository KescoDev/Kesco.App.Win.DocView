# Уточнение приоритета — INCIDENT-48

[Отказы реального запуска и задания агентам](test-session-priority-2026-10-12.md) выполняются прежде revision47 ниже. А исправляет UI crash и электронные формы; Б — annotations/stamps/integrity. Ветки сохраняются.
Прежний запрет Б на все product changes теперь имеет узкое исключение для явно перечисленных read/render/stamp файлов INCIDENT-48. Сначала зафиксировать failing baseline, затем проверять собственные исправления с точными SHA и binary identity; не называть изменённый продукт неизменённым baseline. Остальная matrix revision47 по-прежнему сохраняет независимый baseline.
Сохранить промежуточную работу. Общий Program/config/solution, SQL form reader и UI принадлежат А; imaging/stamp incident paths — Б. Полные границы в INCIDENT-48 имеют приоритет. Остальные правила ниже сохраняются.

---

# Revision47 — замена архивного изображения и независимая проверка качества

Назначение пользователя 12.10.2026 08:25 МСК: отдельные ветки; А — пункт1, Б — пункт6 из списка остатка. Product baseline **d39c8cd35c4390089772b71376e85e2453d15c8a**. Общий activation commit изменяет только документы; обе ветки начинают с него, продукт побайтово соответствует baseline.

| Агент | Ветка | Задание |
|---|---|---|
| А | `codex/agent-a-archive-replacement-2026-10-12` | [A-ARCHIVE-REPLACEMENT-47](agent-a-archive-replacement-2026-10-12.md) |
| Б | `codex/agent-b-image-fidelity-2026-10-12` | [B-IMAGE-FIDELITY-47](agent-b-image-fidelity-2026-10-12.md) |

## Приоритет и полномочия

Это текущее назначение выше исторических START/AGENTS/PAUSED. Работа А прямо в integration относилась только к завершённой revision46; теперь А пишет только свою новую ветку. Б возобновляет работу **только по качеству изображений**, не старый Full performance campaign. Обычные commits/push в назначенную ветку разрешены без повторного согласования; merge/integration/main/чужие refs/tags/submodules не менять. Не создавать master/baseline tags по старым инструкциям. Никаких force/reset/clean/rebase и потери local/untracked экспериментов. При dirty checkout использовать отдельный безопасный worktree/клон.

Публикация задания не запускает внешних агентов. После завершения — отчёт/обычный push и ожидание следующего назначения. Независимые разрешённые части продолжать при локальном blocker, не ожидать другого агента. Нельзя обходить неизвестный контракт или разрешения ради DONE.

## Непересекающееся владение

- А: product изменения только для archive replacement/save/remainder и их фактической desktop composition; собственные unit/integration проверки в tests/DocView.Tests, новый tools/validation/archive-replacement-47, docs/features/archive-replacement-47 и docs/audits/agent-a-archive-replacement-2026-10-12. А единолично ведёт нужные изменения ADR0007/канонического DIV **в своей ветке** с источником решения.
- Б: tools/validation/image-quality-03, tests/DocView.ImageQuality.Validation, новый tools/validation/image-fidelity-47, docs/performance/image-fidelity-47, docs/handoffs/image-fidelity-47 и docs/audits/agent-b-image-fidelity-2026-10-12. Б не меняет src, tests/DocView.Tests, общие solution/props/build scripts, existing GUI runner/GuiProof или product.
- AGENTS, оба START, общие task/ownership документы, общий migration CSV — координатор. Предложения по реестру писать в своём отчёте. Исторические evidence и frozen packages неизменяемы.
- Protected src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs сохраняет blob abf9a00dd0f61be53ee2f8530d805368d6b83e76. Если нужен именно этот файл — показать конкретный diff/причину и запросить отдельное разрешение; продолжить независимый scope.

Ни один физический файл не имеет двух владельцев. Б проверяет baseline, не moving ref А. Product defects от Б: reproducer/expected/actual/pins в собственном handoff; исправления product не включаются автоматически в задание А и не блокируют независимую работу. Проверка будущих fixes только по новому явно переданному immutable SHA.

## Общие границы

Факсы paused. Close122 остаётся DEFERRED_BY_USER_TIMEBOX, новый час не начинается. Не возобновлять Full3×backend benchmark, не менять TIFF default Managed. Cache full-page default OFF; schema/column checks OFF; SQL2008R2 и исходные server-visible SQL операции/поля/transaction boundaries сохраняются. Нет DDL, новых grants, server locks/workflows или изменения схемы для получения CAS. DS registry-first, DS_buh не опрашивать автоматически.

SingleInstance по product/SID/session; --console = GUI+наблюдатель. Обычная консоль показывает raw без маскирования в существующих технических пределах; protected file/export/Git не получают реальные секреты. Не вводить test/reveal console. Не трогать логирование ради побочных задач.

Только свои конечные supervisors/PID+start+session, finite deadlines, normal whole-tree/pipe drain; failed cleanup не PASS. Нет общего stand mutex/слота. Разные checkout/bin/obj/TEMP/artifacts, неизменяемые read-only corpus inputs, выходы только в own directories. Тяжёлые тесты каждого агента последовательны; измерения при соседней нагрузке не объявлять сравнительным benchmark. Не менять исходные TIFF/PDF, существующие документы119/37315, права и данные, чтобы обойти текущие gates.

Нет новой пользовательской поставки продукта. Б может собирать неизменённый baseline Managed/Native для своей проверки и выпускать собственный verification toolkit, без деплоя и перезаписи старых packages. А собирает и проверяет свою реализацию локально.
