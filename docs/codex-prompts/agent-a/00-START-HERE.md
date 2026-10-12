# Агент А — текущее задание A-POSTMERGE-INC48-NOGUI

Перейти безопасно в **codex/docview-rewrite** и выполнить [проверку merge без GUI](../../tasks/agent-a-postmerge-incident48-nogui-2026-10-12.md). Exact merge **a5a30042281f5bee84a4ed264a7a8f772d6e0204**.
Обычный push в integration разрешён только для узких merge corrections/tests/отчёта. Новую ветку не создавать. GUI/DocView/--console/browser windows/profiler/Full/soak не запускать. Сохранить незавершённые parent tasks и все local/untracked; не возобновлять revision47 автоматически.
Полные границы — верхний AGENTS и [review](../../audits/merge-incident48-2026-10-12/coordinator-review.md). Отчёт в docs/audits/merge-incident48-2026-10-12/agent-a-report.md/json, затем ожидать назначения.

---

# Обязательное общее правило — DB-WAIT-CURSOR-01

В верхнем блоке AGENTS.md добавлено требование пользователя: **каждая операция с обращением к БД сопровождается курсором ожидания**. Реализовать общий механизм и desktop integration в текущем пакете до сдачи, с корректным восстановлением и учётом параллельных операций; критерии и границы описаны в AGENTS.md. Сохранить приоритет устранения падения и отказов, не создавать отдельную ветку.

---

# Дополнение INCIDENT-48/6…9

Прочитать [четыре новых замечания и критерии](../../tasks/test-session-followup-2026-10-12.md). После crash — новый документ из PDF; далее формы, фокус поиска, иконки дерева и упрощение page toolbar. Все четыре новых пункта в вашем UI/save scope; imaging файлы Б не править.

---

# Агент А — сначала INCIDENT-48

Прочитать [приоритетное задание](../../tasks/test-session-priority-2026-10-12.md), [разбор лога](../../audits/test-session-2026-10-12/triage.md) и верхний блок AGENTS.md.
Порядок: **INC48-1 UI crash → INC48-5 electronic forms → archive replacement47**. UI/формы/конфигурация и SQL form reader — ваш scope. Imaging/stamp исправления принадлежат Б.
Рабочая ветка прежняя. После scoped исправлений и проверок продолжить revision47 ниже; эти исходные задачи не отменены. Новое назначение выше конфликтующих ограничений revision47 только в явно указанном scope. Не выполнять merge и не возобновлять факсы/close122.

---

# Агент А — A-ARCHIVE-REPLACEMENT-47

Ветка **codex/agent-a-archive-replacement-2026-10-12**. Product baseline **d39c8cd35c4390089772b71376e85e2453d15c8a**.
Прочитать [задание](../../tasks/agent-a-archive-replacement-2026-10-12.md), [общий план и ownership](../../tasks/archive-replacement-image-fidelity-plan-2026-10-12.md) и корневой AGENTS.md.

Последовательно: source/contract decision → разрешённая реализация трёх replacement путей → legacy-shaped UI → focused tests/finite actual GUI → честный handoff/обычный push. Не повторять уже завершённую консоль и merge review. В integration больше не писать; новая отдельная ветка назначена пользователем 12.10.

ADR0007 не ослаблять молча. Неизвестный контракт оформить конкретным решением для координатора, закончить независимые части. Факсы paused, close122 отложен, protected host без отдельного разрешения не менять. Б независимо проверяет качество baseline; его source не импортировать. После сдачи ожидать нового назначения.
