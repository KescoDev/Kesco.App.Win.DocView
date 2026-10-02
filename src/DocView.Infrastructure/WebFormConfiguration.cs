using DocView.Browser.Contracts;

namespace DocView.Infrastructure;

/// <summary>Explicit browser origin configuration; legacy database URL alone never enables production navigation on the stand.</summary>
/// <remarks>Composition reads these non-secret environment values once. Empty configuration disables page opening;
/// no production URL, wildcard, certificate bypass, listener URL ACL or security flag is invented.</remarks>
public sealed record WebFormConfiguration(IReadOnlySet<string> AllowedOrigins,Uri? Fallback)
{
    /// <summary>Reads bounded canonical origins and an optional allowed fallback from process environment.</summary>
    public static WebFormConfiguration FromEnvironment()
    {
        string raw=Environment.GetEnvironmentVariable("DOCVIEW_WEB_ALLOWED_ORIGINS")??"";
        string? fallback=Environment.GetEnvironmentVariable("DOCVIEW_WEB_FORM_FALLBACK");
        if(raw.Length>4096||fallback?.Length>4096)throw new InvalidOperationException("Invalid web form configuration.");
        var origins=new HashSet<string>(raw.Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),StringComparer.Ordinal);
        if(origins.Count>16||origins.Any(x=>!BrowserOrigins.IsOrigin(x)))throw new InvalidOperationException("Invalid web form origins.");
        Uri? address=null;
        if(!string.IsNullOrWhiteSpace(fallback))
        {
            if(!Uri.TryCreate(fallback,UriKind.Absolute,out address)||!BrowserOrigins.Allows(address.AbsoluteUri,origins))
                throw new InvalidOperationException("Invalid web form fallback.");
        }
        return new(origins,address);
    }
}
