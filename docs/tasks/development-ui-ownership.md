# Текущее владение — revision 17

08.10.2026. Приоритет над revision16 и прежними активными пакетами: **Б ACTIVE B-MERGE-R08-R2-WIRING**, **А WAIT**. [Точное задание и whitelist](agent-b-pre-merge-corrections-2026-10-08.md), [review](../audits/pre-merge-review-2026-10-08.md).

Повторный review B 8e149a0 принял M08-R1/M08-D1 scoped; осталось подключить terminal evidence/authority в фактическом DemoIncomingDesktop и проверить именно эту composition. Не повторять принятые матрицы. DemoIncomingDesktop/AcquisitionFeatureFactory и связанные tests/proof уже входят в B-owned roots.

Б работает в codex/agent-b-b13-b14 и сохраняет shared/editor/Imaging/B13/B14 владение. Только на M08-R2 переданы DeliveryCoordinator.cs, DeliveryPorts.cs, DeliveryReceipt.cs, AcquisitionWorkflow.cs и при необходимости AcquisitionViewModel.cs, их связанные tests/proof. А не пишет product/shared/consumer файлы и стенд не занимает. Прочие A-owned feature roots и audit/measurement roots для Б read-only. Подробные постоянные границы [parallel plan](parallel-b13-b18-2026-10-07.md) действуют за пределами этого узкого исключения.

Merge в integration выполняет координатор после review; затем exact post-merge validation выполняет Б. Сейчас новых веток/крупных пакетов нет. Guard438ee53 неизменён, cache default OFF, без полного suite и production acceptance.
