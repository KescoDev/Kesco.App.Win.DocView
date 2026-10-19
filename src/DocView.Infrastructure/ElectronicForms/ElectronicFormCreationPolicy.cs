using System.Globalization;
using DocView.Application;
using DocView.Browser.Contracts;

namespace DocView.Infrastructure;

/// <summary>Адаптер URI нового и дочернего редакторов, исправляющий исходное объединение строк без выдачи странице полномочий изменения приложения.</summary>
/// <remarks>Database HTTP(S) templates, no credentials/fragments, bounded query and exact reserved keys.
/// Managed origin enforcement is optional in the user-authorized domain-stand compatibility mode.
/// Used by B11 client handoffs; B13 separately validates an actual server-save result. No network/browser work or logging.</remarks>
public sealed class ElectronicFormCreationPolicy : IElectronicFormCreationPolicy
{
    /// <inheritdoc />
    public Uri Resolve(NewElectronicFormNavigation navigation)
    {
        if (navigation.Type.TypeId <= 0 || navigation.CurrentPersonId is <= 0 || !Enum.IsDefined(navigation.Direction))
            throw new ArgumentException("Invalid new form intent.");
        var parameters = new List<KeyValuePair<string, string>> { new("docview", navigation.IsMainWindow ? "1" : "2") };
        if (navigation.CurrentPersonId is { } person) parameters.Add(new("currentperson", Number(person)));
        if (navigation.Direction != ElectronicFormDirection.None)
            parameters.Add(new("docDir", navigation.Direction == ElectronicFormDirection.Outgoing ? "out" : "in"));
        return Build(navigation.Type.UrlTemplate, navigation.AllowedOrigins, parameters,
            ["id", "docid", "contractid", "fieldid", "docview", "currentperson", "docDir"]);
    }
    /// <inheritdoc />
    public Uri Resolve(ChildElectronicFormNavigation navigation)
    {
        if (navigation.DocumentId <= 0 || navigation.ContractId <= 0) throw new ArgumentException("Invalid child form intent.");
        return Build(navigation.UrlTemplate, navigation.AllowedOrigins,
            [new("docid", Number(navigation.DocumentId)), new("contractid", Number(navigation.ContractId))],
            ["id", "docid", "contractid"]);
    }
    private static Uri Build(string template, IReadOnlySet<string> origins, IReadOnlyList<KeyValuePair<string, string>> parameters, string[] reserved)
    {
        if (!Uri.TryCreate(template.Trim(), UriKind.Absolute, out var source) || source.Scheme is not ("http" or "https") ||
            source.UserInfo.Length != 0 || source.Fragment.Length != 0 || source.AbsoluteUri.Length > 2048 ||
            BrowserOrigins.EnforceNavigationOrigins && !origins.Contains(source.GetLeftPart(UriPartial.Authority)))
            throw new DocumentContentException("Адрес редактора электронной формы не настроен или не разрешён на этом стенде.");
        var query = new List<KeyValuePair<string, string>>();
        foreach (var part in source.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2); string key = Decode(pair[0]);
            // Зарезервированные ключи сравниваются после декодирования, чтобы кодированные псевдонимы не пронесли второй идентификатор документа.
            if (reserved.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
            query.Add(new(key, pair.Length == 2 ? Decode(pair[1]) : ""));
        }
        query.AddRange(parameters);
        var builder = new UriBuilder(source) { Query = string.Join('&', query.Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value))) };
        if (builder.Uri.AbsoluteUri.Length > 4096) throw new DocumentContentException("Параметры электронной формы превышают допустимый размер.");
        return builder.Uri;
    }
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Decode(string text)
    {
        for (int i = 0; i < text.Length; i++) if (text[i] == '%')
        {
            if (i + 2 >= text.Length || !Uri.IsHexDigit(text[i + 1]) || !Uri.IsHexDigit(text[i + 2]))
                throw new DocumentContentException("Параметры адреса электронной формы некорректны."); i += 2;
        }
        return Uri.UnescapeDataString(text.Replace('+', ' '));
    }
}
