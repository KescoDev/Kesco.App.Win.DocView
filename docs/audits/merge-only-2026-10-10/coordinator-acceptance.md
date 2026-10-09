# MERGE-ONLY-07 — ACCEPTED_SCOPED / PASS_MERGE_ONLY

10.10.2026 координатор проверил report.md/json из **b076a98120c8fceefc8ef4b8b77185e30634d799**. Complete=true, PASS_MERGE_ONLY, remaining_merge_defects=0; product corrections отсутствуют. Разрешён переход к двум самостоятельным функциональным пакетам. Это не полная приёмка B19/B20/production.

Принятый product **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**. Общая исходная база новых веток **b076a98120c8fceefc8ef4b8b77185e30634d799**, tree **86b10b9a0acfb4028aaff5880d397a0b9fb5715c** (отчёт и отдельная обёртка проверки, product не менялся).

## Проверенные основания

- Git подтверждает product tree и parents410b6e241a2a73076e0e2eb3d80287f08039d137 / dbc8facd488751cb6fe89e33a83f72b9de535f17 / 504e35363f75c12ce795ec46d19db3c4b3dba624.
- Реально собранный checkout9698ca11dff2456ad5b19c7dfb11184d03372322/tree791be16217a5d59bd57d9920dd79ed6544244cf6 отличается от product только coordinator docs. После него добавлены report.md/json и Invoke-Merge07Proof.ps1; src/tests/existing probes не менялись.
- Report содержит80 разных именованных тестов:80 passed,0 failed/skipped.14 invocations PASS с normal exit/own process tree/pipes drained и mutex returned, без forced/foreign cleanup.
- ActualEntry18, NativeForms39, NativeSql14, ActualReadiness4, ActualError2, ActualLegacy4, ActualForward3 и PrintWorker15 checks; actual splash cancel exit0 отдельно. NativeSql — реальные read-only/контролируемые ошибки SqlClient с compiled session/presenter; mutation/browser/Report2005 domain ports controlled, не live business acceptance.
- Общий WPF DLL123701512A943DC010B9DE240817287C2CDAC702E712D2C3A1DF7310A82D6A7A одинаков в probe manifests. Main apphostC9A5D7B3E974EC4007DB06B7E15BA2544C8A48B7D393A0EC24B960EC189887FE. Первый failed invocation отсутствует по отчёту.
- Сборка без ошибок; CS4014 deferred message callback и platform warnings раскрыты как прежние, не merge defects. CS4014 уже включён в новый пакет А.
- Просмотрен новый55-line wrapper: unique Local mutex, private TEMP, bounded build/GUI deadlines, existing owned-process supervisor, proof hash admission, finally release. Новый wrapper не меняет product/Guard.

## Пределы review

Координатор выполнил Git/source/report review; сам Windows/WPF/SQL не запускал, частные raw receipts/TRX/screenshots не открывал и бинарные файлы не пересобирал. Их hashes и scoped assertions — evidence агента. Protected пользовательский untracked file не читался агентом по отчёту, сохранность локального файла координатор удалённо не подтверждал.

Native menu/factory wiring, MessageOnEndSign, native fax recipients, BGA005/007 overwrite contract и HTML renderer остаются backlog. Реальные домен/обычный оператор/SQL2008R2/devices/внешние origins, новая RC публикация и post-B20 audit не приняты.

## Решение

MERGE-ONLY-07 закрыт scoped; право А на product corrections в integration завершено. Активировать **A-DESKTOP-INTEGRATION-08** в **codex/agent-a-desktop-integration-2026-10-10** и **B-NATIVE-CONTRACTS-FAX-08** в **codex/agent-b-native-contracts-fax-2026-10-10**. Оба пакета примерно8часов +2–3часа резерва, exclusive ownership32, без ожидания чужой moving ветки. Общая база сохранена; старые refs не удалять.
