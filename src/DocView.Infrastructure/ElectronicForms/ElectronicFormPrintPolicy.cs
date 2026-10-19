using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Точное исходное ветвление; HTML требует исходного средства отрисовки печатного шаблона без запасного экспериментального IE.</summary>
public static class ElectronicFormPrintPolicy
{
    /// <summary>Строит исходные метаданные PrintUrl без сети, отрисовки и печати; противоречивые существующие идентификаторы отклоняются.</summary>
    public static ElectronicFormHtmlPrintCommand Html(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, IEnumerable<string> allowedOrigins)
    {
        facts.Validate(); template.Validate();
        if (!facts.Templates.Contains(template)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (template.PrintType is not (0 or 1 or 2 or 3) || template.PrintType == 1 && !template.Url.StartsWith("http", StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (!Uri.TryCreate(template.Url, UriKind.Absolute, out var original) || original.Scheme is not ("http" or "https") ||
            original.UserInfo.Length != 0 || original.Fragment.Length != 0 || !allowedOrigins.Any(value => Uri.TryCreate(value, UriKind.Absolute, out var allowed) &&
                allowed.UserInfo.Length == 0 && allowed.Query.Length == 0 && allowed.Fragment.Length == 0 && allowed.AbsolutePath == "/" &&
                string.Equals(original.GetLeftPart(UriPartial.Authority), allowed.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        string id = facts.Document.DocumentId.ToString(CultureInfo.InvariantCulture);
        string baseUrl = template.Url.EndsWith('=') ? template.Url + id : template.Url;
        if (!template.Url.EndsWith('=')) baseUrl = Add(baseUrl, "id", id);
        else Check(baseUrl, "id", id);
        string full = Add(Add(baseUrl, "docviewprint", id), "docviewtypeid", template.FormId.ToString(CultureInfo.InvariantCulture));
        return new(facts.Document.DocumentId, template.FormId, new(baseUrl), new(full), template.PrintType switch
            { 2 => PrintOrientation.Portrait, 3 => PrintOrientation.Landscape, _ => PrintOrientation.Auto });
        static string[] Existing(string url, string key) => new Uri(url).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2)).Where(pair => Uri.UnescapeDataString(pair[0]).Equals(key, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Length == 2 ? Uri.UnescapeDataString(pair[1]) : "").ToArray();
        static void Check(string url, string key, string value)
        { var existing = Existing(url, key); if (existing.Length > 1 || existing.Length == 1 && existing[0] != value) throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
        static string Add(string url, string key, string value)
        {
            Check(url, key, value); if (Existing(url, key).Length == 1) return url;
            return url + (url.EndsWith('?') || url.EndsWith('&') ? "" : new Uri(url).Query.Length == 0 ? "?" : "&") + key + "=" + value;
        }
    }
    /// <summary>Строит исходную команду отчёта только для типа один с логическим путём отчёта.</summary>
    public static ElectronicFormReportCommand Report(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template,
        string? endpoint, IEnumerable<string> allowedOrigins, Guid scopeId, DateTime capturedNow)
    {
        facts.Validate(); template.Validate();
        if (!facts.Templates.Contains(template)) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (template.PrintType != 1 || template.Url.StartsWith("http", StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable); // Original HTML/IE print-template contract is deferred.
        var command = new ElectronicFormReportCommand(scopeId, facts.Document.DocumentId, template.FormId,
            Fingerprint(facts, template), template.Url, endpoint ?? "", [.. allowedOrigins], capturedNow.ToString(CultureInfo.CurrentCulture), template.PaperSize);
        try { command.Validate(); } catch (ArgumentException) { throw new DeliveryRefusalException(DeliveryIssue.Unavailable); }
        return command;
    }
    /// <summary>Клиентский хеш фактических зафиксированных метаданных источника; в поле версии БД не записывается.</summary>
    public static string Fingerprint(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { OriginKind = facts.Origin.GetType().FullName,
            Origin = JsonSerializer.SerializeToElement(facts.Origin, facts.Origin.GetType()), facts.Document,
            facts.DataModifiedAt, facts.DataModifiedBy, Template = template })));
}
