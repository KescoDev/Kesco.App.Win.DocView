using System.Globalization;
using System.Text.RegularExpressions;

namespace DocView.Browser.Contracts;

/// <summary>Декодирует прежний ответ DlgRez/RetVal из cookie документа, не раскрывая cookie и названия при межпроцессной передаче.</summary>
public static class LegacyCookieSelection
{
    private static readonly Regex Records = new(
        "(?<id>((?!%1F).)+)%1F(?<name>((?!%1E).)+)(%1E|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>Фиксирует результат закрытия страницы для точного сеанса выбора под управлением приложения.</summary>
    /// <remarks>Names are display hints in legacy; the desktop re-reads current names and rights by ID.
    /// The separators stay encoded until records are split, as in PersonDialog/UserDialog.
    /// Missing/zero DlgRez cancels; successful results require at least one valid ID.
    /// No document cookie is ever used as a session capability or an origin grant.</remarks>
    public static EmbeddedSelectionProposal Read(string? documentCookie, BrowserBootstrap session, string actualOrigin)
    {
        session.Validate();
        if (session.Intent is not { } intent || session.Origin != actualOrigin)
            throw new InvalidDataException("Legacy cookie session mismatch.");
        if (documentCookie is { Length: > BrowserProtocol.MaxBytes })
            throw new InvalidDataException("Legacy cookie reply exceeds its bound.");
        string? result = null, values = null;
        // CookieCollection.GetCookie выбирает первое имя с точным регистром; значения обрезаются по краям, но здесь не декодируются из URL.
        foreach (string part in (documentCookie ?? "").Split(';'))
        {
            int separator = part.IndexOf('=');
            if (separator < 0) continue;
            string name = part[..separator].Trim(), value = part[(separator + 1)..].Trim();
            if (name == "DlgRez") result ??= value;
            if (name == "RetVal") values ??= value;
        }
        var ids = new List<int>();
        if (result is not null and not "0" && values is not null)
        {
            foreach (Match match in Records.Matches(values))
            {
                // Прежнее приложение игнорирует отдельные неверные числовые записи. Выбор рабочего стола допускает только положительные идентификаторы.
                if (int.TryParse(match.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)
                    && id > 0 && !ids.Contains(id)) ids.Add(id);
                if (ids.Count > 100) throw new InvalidDataException("Legacy selection exceeds its bound.");
            }
        }
        if (!intent.Multiple && ids.Count > 1)
            throw new InvalidDataException("Legacy single selection returned several IDs.");
        var proposal = new EmbeddedSelectionProposal(Guid.NewGuid(), session.SessionId, session.Capability,
            actualOrigin, ids.Count > 0 ? "result" : "cancel", intent.Kind, ids.ToArray());
        proposal.Validate();
        return proposal;
    }
}
