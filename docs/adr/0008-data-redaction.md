# ADR 0008: .NET classification и единая redaction policy

03.10.2026, обязательный подход выбран пользователем. Список SensitiveNames не
защищает от переименованного поля, неизвестного объекта или dynamic message.
Regex маскировка после записи уже не предотвращает утечку в файл/консоль/почту.

Используем Microsoft.Extensions.Compliance.Abstractions/Redaction и
Microsoft.Extensions.Telemetry 10.10.0, MIT. Portable taxonomy Confidential/Personal
и classification attributes принадлежат Application; стандартный ErasingRedactor,
fallback erasure и EnableRedaction — общей Infrastructure composition.
Классифицированные параметры стираются до отправки provider/queues/sinks.
Это не сетевой telemetry collector: sampling/buffering/exporters/enrichment
raw exceptions не активируются. HMAC/pseudonymization не нужны для текущих
сценариев; секреты и ненужные personal values лучше вообще не передавать в событие.

Typed LoggerMessage contracts предпочтительны для новых событий. Runtime startup /
cache events уже generated; остальные audited fixed ILogger templates остаются
совместимыми. CA2254 production source запрещает dynamic templates при сборке.
Один closed reviewed field/type boundary защищает ordinary events/scopes:
unknown arbitrary data маскируется, numeric IDs/counts/timings и fixed technical
codes допускаются по контракту. SensitiveNames остаётся дополнительной защитой.
Approval нового поля требует анализа значения/источника, а не добавления имени
как доказательства безопасности. Одинаково для всех уровней и всех приёмников.

Exception messages/Data/document payloads не передаются Serilog; email сохраняет
только safe context и полные method stacks. Существующие raw exception objects
заимствуются лишь на время безопасного извлечения. Стандартная classification
не исправляет ошибочную разметку разработчиком; source review и regression tests
остаются обязательными. Tests проверяют classified value под безопасным именем,
unknown scopes/renamed fields, typed schema, disk/Debug console/fake email.

[.NET classification](https://learn.microsoft.com/en-us/dotnet/core/extensions/data-classification),
[.NET redaction](https://learn.microsoft.com/en-us/dotnet/core/extensions/data-redaction),
[source-generated logging](https://learn.microsoft.com/en-us/dotnet/core/extensions/logging/source-generation).
