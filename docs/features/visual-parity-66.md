# Visual parity: Legacy components and three pilots

26.10.2026. А66 ACTIVE по назначению `82e49370`, work branch
`codex/docview-rewrite`. GUI А65 отложено пользователем, не PASS; к нему не
возвращаться без отдельного назначения. Все его IDs/receipts/pins сохранены.

Цель — воспроизведение legacy, включая размеры, шрифты, подписи, иконки,
состояния и поведение. Сходство «на глаз» и functional PASS этого не заменяют.
Порядок: Поиск → Сохранение в архив → общая Email/Disk. Общие компоненты
меняются после установления повторяющегося runtime-контракта, без нового дизайна
или массовой правки остальных форм до review пилотов.

## Воспроизводимые материалы

- [Задание и критерии](../tasks/agent-a-visual-parity-66-2026-10-25.md).
- [Подтверждение начала](../audits/agent-a-visual-parity-66-2026-10-25/acknowledgement.md).
- [Tooling и команды](../audits/agent-a-visual-parity-66-2026-10-25/tooling.md).
- [Карта legacy/WPF](../audits/agent-a-visual-parity-66-2026-10-25/form-map.md).
- [Реестр форм](../audits/agent-a-visual-parity-66-2026-10-25/form-registry.json).
- [Матрица состояний](../audits/agent-a-visual-parity-66-2026-10-25/pilot-state-matrix.json).

Source passports сохраняют источник и hash, но не выдумывают inherited font,
runtime position, resource fallback или DPI. Semantic mapping подтверждается
по реальным элементам; технические UIA деревья не сравниваются один к одному.
Original legacy source и закрытые пользовательские файлы не помещаются в новый
инструмент и не переписываются ради удобного эталона.

## Текущие границы

Setup/restore/build и authored comparator controls выполняются отдельно от
physical capture и UIA smoke. Неизвестный physical monitor DPI не заменяется
GetDpiForWindow или96 по умолчанию. LayoutTransform/PNG resampling не используются
для имитации100/150%. Полная visual acceptance всех трёх пилотов — NOT_RUN.

Search — диагностический real-form fixture уже снят при100/150%; actual constructor и
Load сохраняются, пустой XML; исключаются Program.Main, Receive, search/save и
catalog actions. Legacy Options читает и пишет общий HKCU даже на Load, поэтому
нужен отдельный process-local профиль; это диагностический fixture, не обычный
legacy app entry. Пустой Disk fixture собран и прошёл code review, но не запускался. ArchiveSave presave и Email auto-Show/загрузки ещё требуют
отдельно проверенного безопасного dependency contract. Без этого их не запускают.

Protected host, Native/cacheOFF/RAM lifetime/SQL0+120, SingleInstance/focus/tray и
paused факсы сохраняются. Снимки и инструмент остаются dev/test evidence, не
дистрибутив. Ни SQL production writes, ни реальные письма/печать/сканирование этим
этапом не разрешены.

Текущий прогресс и границы: [receipt](../audits/agent-a-visual-parity-66-2026-10-25/progress-2026-10-26.json).
Реальный tooling smoke прошёл при100%/150%: повтор0pixels, контрольный сдвиг6DIP обнаружен.
WPF Search initial загружен и штатно закрыт с0SQL/0write; screenshot после отключенияRDP
заблокирован GetCursorPos AccessDenied. Это не paired visual acceptance.
