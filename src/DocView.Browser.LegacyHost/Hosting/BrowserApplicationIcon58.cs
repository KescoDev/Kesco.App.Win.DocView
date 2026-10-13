namespace DocView.Browser.LegacyHost;

/// <summary>Each native Form owns an independent Icon retaining the original ICO frames.</summary>
internal static class BrowserApplicationIcon58
{
    internal static Icon Load()
    {
        using var stream = typeof(BrowserApplicationIcon58).Assembly.GetManifestResourceStream("DocView.Browser.Icon")
            ?? throw new InvalidDataException("The original DocView browser icon resource is missing.");
        using var original = new Icon(stream);
        return (Icon)original.Clone();
    }
}
