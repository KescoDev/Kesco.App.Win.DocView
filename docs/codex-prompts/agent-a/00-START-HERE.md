# Агент А — A-ARCHIVE-REPLACEMENT-47

Ветка **codex/agent-a-archive-replacement-2026-10-12**. Product baseline **d39c8cd35c4390089772b71376e85e2453d15c8a**.
Прочитать [задание](../../tasks/agent-a-archive-replacement-2026-10-12.md), [общий план и ownership](../../tasks/archive-replacement-image-fidelity-plan-2026-10-12.md) и корневой AGENTS.md.

Последовательно: source/contract decision → разрешённая реализация трёх replacement путей → legacy-shaped UI → focused tests/finite actual GUI → честный handoff/обычный push. Не повторять уже завершённую консоль и merge review. В integration больше не писать; новая отдельная ветка назначена пользователем 12.10.

ADR0007 не ослаблять молча. Неизвестный контракт оформить конкретным решением для координатора, закончить независимые части. Факсы paused, close122 отложен, protected host без отдельного разрешения не менять. Б независимо проверяет качество baseline; его source не импортировать. После сдачи ожидать нового назначения.
