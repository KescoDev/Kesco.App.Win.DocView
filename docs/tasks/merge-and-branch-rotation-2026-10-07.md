# Актуальный порядок merge и дальнейшей работы — 07.10.2026

1. Объединены A 2df2f012d31aff974ca7aea52c233d617920f74e и B 438ee5392d9394294ae77020039fe8a1b55f81d8: source e83cb9abffdc8103ef4ddd39bf558238281129d5, tree 34752a7af1c712e7219aae8be5b126b829325e8e. Guard priority B 438ee53; [manifest](guard-priority-merge-manifest-2026-10-07.json).
2. **Б** выполняет MERGE-VAL-03 [точного source](post-merge-guard-validation-2026-10-07.md), А ждёт. Это последняя поправка пользователя к прежнему назначению А.
3. При FAILED/BLOCKED обязательного integration gate — review, узкая correction и проверка обновлённого source; никаких новых больших пакетов. Known disabled IE resource/real form gate сохраняется отдельно и не выдаётся за реализованный функционал.
4. После SUCCESS и coordinator acceptance — две новые ветки от единой проверенной базы. Б получает весь остаток B13–B14 одним заданием, А B15–B18 одним заданием. Предварительно закрепить output/save контракты и ownership; затем работа без остановок на каждом подэтапе, с проверками внутри пакета.
5. Публиковать команды перехода в START-HERE, сохранять локальную/untracked работу и историю. Main/deploy/submodules/DB schema не менять; доказательства вне integration Git.

Предыдущий порядок сохранён в истории Git. Не применять старые задания с Global guard или назначением post-merge проверки А.
