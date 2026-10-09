# Текущее владение — revision23

09.10.2026 10:46 МСК. MERGE-VAL-05 принят scoped; два новых независимых пакета по поручению пользователя.

| Область | А | Б |
| --- | --- | --- |
| Задание | [B19–B20 и подготовка домена](agent-a-b19-b20-domain-prep-2026-10-09.md) | [Аудит B01–B18](agent-b-b01-b18-gap-audit-2026-10-09.md) |
| Ветка | `codex/agent-a-b19-b20-domain-prep-2026-10-09` | `codex/agent-b-b01-b18-gap-audit-2026-10-09` |
| Product source | B19/settings/localization/commands и B20 packaging/preflight, необходимые общие wiring; семантика B01–B18 сохраняется | Read-only exact исходной базы |
| Registry/DIV/feature docs | B19/B20 и связанные решения; прочие статусы не повышать | Только предложения в своём audit root |
| Отчёты/helpers | docs/features/b19-b20/, docs/deployment/, docs/audits/agent-a-b19-b20-domain-2026-10-09.md/.json; собственные B19/B20/deployment проверки | docs/audits/b01-b18-gap-audit-2026-10-09/, новые tools/validation/b01-b18-gap-audit/ |
| Интеграция/tasks/state | Координатор | Координатор |

А не пишет в audit/helper roots Б. Б не меняет existing source/tests/helpers/Guard/config/registry/DIV, не внедряет product fixes. Найденный Б B19 gap передаётся как evidence/recommendation; А не ждёт полного B отчёта для независимой реализации. Для финального B20 signoff все обязательные B01–B18 gaps должны быть учтены, предварительный snapshot не равен окончательной приёмке.

Общая исходная база `b27bde2863f30f850e3ac9930f627838bae7d699`; продукт `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`. Оба новых branch от одинакового coordinator rotation commit. Не merge чужой moving ref; объединение — координатор после handoff/review. Старые ветки сохранить, новые задания получить в отдельном worktree без затирания пользовательских файлов.

Нет общей блокировки стенда ни между сеансами, ни внутри одного. Только уникальные invocation/owned PID+starttime+SessionId/descendants/fixtures, finite supervisor и cleanup своих процессов. Cache OFF, schema checks OFF, неизменность DB server-visible patterns. Подготовка домена не включает неизвестные production endpoints/account/driver/firewall/DB изменения. Latest USER_DEFERRED gates сохраняются.

Эта revision заменяет прежние ownership21/22, A validation-only и B WAIT. Старые отчёты/инструкции — история.
