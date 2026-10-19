namespace DocView.Browser.Contracts;

/// <summary>Закрытое намерение перехода по пользовательской ссылке; исходный адрес не включается в диагностику.</summary>
public sealed record BrowserExternalLink59(Guid Id, string Address)
{
    public Uri Validate()
    {
        if (Id == Guid.Empty || Address is null || Address.Length > 4096 || Address.Any(char.IsControl) ||
            !Uri.TryCreate(Address, UriKind.Absolute, out var uri) || !BrowserOrigins.IsHttp(uri) || uri.UserInfo.Length != 0)
            throw new InvalidDataException("Invalid external web link.");
        return uri;
    }
    public override string ToString() => nameof(BrowserExternalLink59);
}

public static class BrowserWebLinks59
{
    public static bool IsSelectionCallback(Uri uri, BrowserBootstrap? session)
    {
        if (session is not { CookieResponseOnly: false } || !Uri.TryCreate(session.CallbackUri, UriKind.Absolute, out var callback)) return false;
        return BrowserOrigins.Origin(uri) == BrowserOrigins.Origin(callback) &&
            (uri.AbsolutePath == callback.AbsolutePath || uri.AbsolutePath == callback.AbsolutePath + "/result" || uri.AbsolutePath == callback.AbsolutePath + "/cancel");
    }
    /// <summary>Относительные веб-ссылки разрешаются относительно фактического документа; фрагменты и действия сценариев остаются внутри него.</summary>
    public static bool TryResolve(string? target, string? document, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(target) || target.Length > 4096 || target.Any(char.IsControl) ||
            !Uri.TryCreate(document, UriKind.Absolute, out var source) || !BrowserOrigins.IsHttp(source) ||
            !Uri.TryCreate(source, target, out var resolved) || !BrowserOrigins.IsHttp(resolved) || resolved.UserInfo.Length != 0)
            return false;
        if (resolved.Fragment.Length != 0 && resolved.GetLeftPart(UriPartial.Query) == source.GetLeftPart(UriPartial.Query)) return false;
        uri = resolved; return true;
    }
}
