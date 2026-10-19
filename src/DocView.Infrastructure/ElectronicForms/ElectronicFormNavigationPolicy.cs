using System.Globalization;
using DocView.Browser.Contracts;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Exact DocControl.ShowHTMLDoc URL construction after independently validating the authorized source.</summary>
/// <remarks>An authorized document reader may grant only its type template's exact origin (DIV-172).
/// Stand navigation requires no allow-list by default; the configured restriction is an explicit environment opt-in.
/// No file/credential/executable scheme is allowed.
/// B57 restores the legacy case-sensitive replacement and original query ordering; no query canonicalization/deduplication.</remarks>
public sealed class ElectronicFormNavigationPolicy:IElectronicFormNavigationPolicy
{
    /// <inheritdoc />
    public Uri Resolve(ElectronicFormNavigation navigation)
    {
        if(navigation.Metadata.DocumentId<=0||navigation.Metadata.TypeId<=0)throw new ArgumentException("Invalid form identity.");
        var template=navigation.Metadata.UrlTemplate??"";Uri? source=template.Length==0?navigation.SettingsFallback:
            Uri.TryCreate(template,UriKind.Absolute,out var parsed)?parsed:null;
        if(source is null||!source.IsAbsoluteUri||source.Scheme is not("http" or "https")||source.UserInfo.Length!=0
            ||source.AbsoluteUri.Length>2048
            ||BrowserOrigins.EnforceNavigationOrigins&&!(template.Length>0&&navigation.AuthorizeDocumentTypeOrigin)
                &&!navigation.AllowedOrigins.Contains(source.GetLeftPart(UriPartial.Authority)))
            throw new DocumentContentException("Адрес электронной формы не настроен или не разрешён на этом стенде.");
        // DocControl.cs:5671-5689. The normal branch uses "1" even in a separate
        // window when Subscribe is empty; IsMain only participates in the legacy catch.
        string address=template.Length==0?source.OriginalString:template;
        string identity="id="+navigation.Metadata.DocumentId.ToString(CultureInfo.InvariantCulture)+"&docview="+
            (navigation.Subscription!=Guid.Empty?navigation.Subscription.ToString("D"):"1");
        address=address.IndexOf("id=",StringComparison.Ordinal)>0?address.Replace("id=",identity,StringComparison.Ordinal):
            address+(address.IndexOf('?')>0?"&":"?")+identity;
        if(!navigation.ShowWebPanel||!navigation.Metadata.HasImages)address+="&NoSign=1";
        if(address.Length>4096||!Uri.TryCreate(address,UriKind.Absolute,out var result)||
            !BrowserOrigins.IsHttp(result)||result.UserInfo.Length!=0||BrowserOrigins.Origin(result)!=BrowserOrigins.Origin(source))
            throw new DocumentContentException("Параметры электронной формы превышают допустимый размер или меняют разрешённый источник.");
        return result;
    }
}
