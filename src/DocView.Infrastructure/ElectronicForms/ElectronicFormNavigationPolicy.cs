using System.Globalization;
using DocView.Browser.Contracts;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>URI/query adapter for DocControl.ShowHTMLDoc, preserving document/subscription/NoSign semantics without global string replacement.</summary>
/// <remarks>An authorized document reader may grant only its type template's exact origin (DIV-172).
/// Stand navigation requires no allow-list by default; the configured restriction is an explicit environment opt-in.
/// No file/credential/executable scheme is allowed.
/// DIV-064 fixes ambiguous duplicate id/docview parameters; other template values remain semantically unchanged.</remarks>
public sealed class ElectronicFormNavigationPolicy:IElectronicFormNavigationPolicy
{
    /// <inheritdoc />
    public Uri Resolve(ElectronicFormNavigation navigation)
    {
        if(navigation.Metadata.DocumentId<=0||navigation.Metadata.TypeId<=0)throw new ArgumentException("Invalid form identity.");
        var template=navigation.Metadata.UrlTemplate?.Trim()??"";Uri? source=template.Length==0?navigation.SettingsFallback:
            Uri.TryCreate(template,UriKind.Absolute,out var parsed)?parsed:null;
        if(source is null||!source.IsAbsoluteUri||source.Scheme is not("http" or "https")||source.UserInfo.Length!=0
            ||source.Fragment.Length!=0||source.AbsoluteUri.Length>2048
            ||BrowserOrigins.EnforceNavigationOrigins&&!(template.Length>0&&navigation.AuthorizeDocumentTypeOrigin)
                &&!navigation.AllowedOrigins.Contains(source.GetLeftPart(UriPartial.Authority)))
            throw new DocumentContentException("Адрес электронной формы не настроен или не разрешён на этом стенде.");
        var query=new List<KeyValuePair<string,string>>();bool noSign=!navigation.ShowWebPanel||!navigation.Metadata.HasImages;
        foreach(var part in source.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries))
        {
            var pair=part.Split('=',2);string key=Decode(pair[0]),value=pair.Length==2?Decode(pair[1]):"";
            if(key.Equals("id",StringComparison.OrdinalIgnoreCase)||key.Equals("docview",StringComparison.OrdinalIgnoreCase)
                ||noSign&&key.Equals("NoSign",StringComparison.OrdinalIgnoreCase))continue;
            query.Add(new(key,value));
        }
        query.Add(new("id",navigation.Metadata.DocumentId.ToString(CultureInfo.InvariantCulture)));
        query.Add(new("docview",navigation.Subscription!=Guid.Empty?navigation.Subscription.ToString("D"):navigation.IsMainWindow?"1":"2"));
        if(noSign)query.Add(new("NoSign","1"));
        var builder=new UriBuilder(source){Query=string.Join('&',query.Select(x=>Uri.EscapeDataString(x.Key)+"="+Uri.EscapeDataString(x.Value)))};
        if(builder.Uri.AbsoluteUri.Length>4096)throw new DocumentContentException("Параметры электронной формы превышают допустимый размер.");
        return builder.Uri;
    }
    private static string Decode(string text)
    {
        for(int i=0;i<text.Length;i++)if(text[i]=='%')
        {if(i+2>=text.Length||!Uri.IsHexDigit(text[i+1])||!Uri.IsHexDigit(text[i+2]))throw new DocumentContentException("Параметры адреса электронной формы некорректны.");i+=2;}
        return Uri.UnescapeDataString(text.Replace('+',' '));
    }
}
