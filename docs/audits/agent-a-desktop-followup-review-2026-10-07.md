# A-DEV-05 — review follow-up R1/E1, 07.10.2026

Проверен candidate `ae87bf881f8a32af6e83122bd80bb6aea144917d` относительно coordinator
`9ee16bfb686b5e83f01dda06cee4e2b480d0bc4f`:5 commits,23 changed paths.
Изменены только собственный `tools/validation/workspace-composition/**`, handoff и
`docs/audits/agent-a-desktop-evidence/**`. Product `src/**`, проекты, DB,
31 View Б, shared supervisor, LegacyParityVisuals/CommandIcons и coordinator files
не менялись.

Итог: **A05-R1 закрыт по source review; A05-E1 закрыт как доступная доставка.
Полная визуальная/production приёмка пакета не выдана: открыт A05-V1 по
противоречивому дочернему кадру.** Это review текущего A-DEV-05, не новый
функциональный этап.

## A05-R1 — CLOSED

Проверенный guard `b4769f14a40fee947a9c0012ac9d2c22a9398feb` делает preflight после
каждого normal/new/abandoned acquire, проверяет exit своего case и новый inventory
до следующего case/final success, отличает возврат mutex от доказанного reusable
stand и сохраняет первый failure. False finite wait, отсутствующий receipt,
неизвестный identity, живой точный PID/start-time/executable и недоступный
inventory не считаются успехом. Чужие процессы guard не завершает.

Исполнитель сообщил 17/17 focused PASS, exit0 на том же SHA через изолированные
ports/process doubles. Координатор просмотрел фактический guard/harness/wrapper и
сверил их SHA-256 с provenance. Windows mutex/GUI/SQL независимо не запускались;
старые GUI-прогоны новым guard ретроспективно не переаттестованы.

## A05-E1 — CLOSED как доставка review evidence

Координатор скачал и реально просмотрел 12/12 опубликованных PNG: main/child
navigation, narrow messages, upper signatures, minimum child actions,
properties dates/local card, A04 target/reopen/delete recovery и два собственных
A03 before. SHA-256 и размеры всех12 совпали с manifest. Также совпали hashes
четырёх JSON bundles и трёх изменённых PS sources.

Материал подтверждает заявленный synthetic composition/standalone scope, но не
matched legacy runtime, иной native DPI, production SQL2008R2, B13/browser/native
gates или полную visual parity. Фактический monitor/window DPI не записан;
legacy остаётся SOURCE_REFERENCE_ONLY. Директория
`docs/audits/agent-a-desktop-evidence/**` — REVIEW-ONLY и целиком исключается
из будущего integration/main tree.

Точный commit дополненного handoff: `4561fa2924a687cf18a797b13c26636cabc15b37`.
В provenance он указан сокращённо как `4561fa2`; это исправить вместе с
следующей docs-only публикацией и пересчитать hash provenance в manifest.

## A05-V1 — OPEN, конкретная correction batch

В `a05-child-band.png` combo показывает страницу2, а footer — страницу3 после
заявленного Page2 assertion. Это действительно видно на опубликованном файле и
уже честно отмечено исполнителем. UIA PASS, отдельный SQL child page1 и следующий
случайный PASS не доказывают согласованность painted/current state и не закрывают
W02.

Нужна [узкая диагностика и доказательство одной стабильной revision](../tasks/agent-a-desktop-visual-consistency-followup.md).
До неё реализация A04 и W01–W05/M01 остаётся source-reviewed без найденного
product blocker, R1/E1 закрыты, но весь пакет не принят как visual/runtime.
Full suite, старые matrices и новый функциональный этап не нужны.

У Б remote `5610ef2d52ba614ae492bdd774605d8154b627ef` содержит только coordinator
синхронизацию; результата B-UI-04/handoff пока нет. Его revision5 assignment
продолжается без изменений.
