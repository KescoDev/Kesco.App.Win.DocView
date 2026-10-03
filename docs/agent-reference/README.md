# Подробные правила агента

Постоянные ограничения и порядок восстановления находятся в
[AGENTS.md](../../AGENTS.md). Эта папка хранит перенесённые подробные разделы:
они не удалены и не требуют загрузки целиком при каждом новом контексте.
Открывать нужный документ перед работой в соответствующей области.

| Тема | Документ |
| --- | --- |
| Решения рабочего checkout, функции, команды сборки/GUI | [workspace-decisions](workspace-decisions.md) |
| Слои, MVVM, UI, async, производительность, БД, зависимости | [architecture-runtime](architecture-runtime.md) |
| XML docs, назначение, usage, ownership, concurrency, ADR, README | [code-documentation](code-documentation.md) |
| Логи, privacy, уровни, отчётность и GUI-полномочия | [logging-and-gui](logging-and-gui.md) |
| Исследование legacy и ThreadReanimator | [legacy-investigation](legacy-investigation.md) |
| Обязательное покрытие и организация проверок | [testing](testing.md), [testing-strategy](testing-strategy.md) |
| Стенд, синтетические данные, image corpus и provenance | [stand-data](stand-data.md) |
| Workflow, согласования, Git/baseline, submodules, build, security | [workflow-and-git](workflow-and-git.md) |

Разделы сохранены из прежнего AGENTS.md, включая исторические формулировки.
Текущие указания пользователя и краткий AGENTS.md имеют приоритет: в частности,
no-push, отложенное разделение Git, делегирование любого DIV и выбора permissive
зависимостей, поэтапный порядок тестирования и отключение schema/build-column
checks заменяют противоречащие старые требования. Не просить повторного согласия
на уже разрешённую работу. Указания «above/below» в перенесённом тексте относятся
к соответствующим разделам этой карты; пути в code spans — от корня checkout.

Перенос проверен конкатенацией исходных разделов: текст инструкций не потерян;
относительные Markdown-ссылки пересчитаны для нового расположения.
