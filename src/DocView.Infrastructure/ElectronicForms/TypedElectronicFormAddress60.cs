using System.Globalization;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Написание и порядок параметров DBDocsStyle.CreateNewDoc/createAnswerItem_Click.</summary>
public sealed class TypedElectronicFormAddress60 : ITypedElectronicFormAddress60
{
    public Uri Resolve(TypedElectronicFormTarget60 target, int documentId, int? currentPersonId)
    {
        if (documentId <= 0 || target.TypeId <= 0 || target.FieldId is < 0 || currentPersonId is <= 0)
            throw new ArgumentException("Invalid typed form identity.");
        if (!Uri.TryCreate(target.UrlTemplate, UriKind.Absolute, out var source) || source.Scheme is not ("http" or "https") || source.UserInfo.Length > 0)
            throw new DocumentContentException("Нет формы создания документа.");
        var values = new List<string>();
        if (currentPersonId is { } person) values.Add("currentperson=" + person.ToString(CultureInfo.InvariantCulture));
        values.Add("docID=" + documentId.ToString(CultureInfo.InvariantCulture));
        if (target.FieldId is > 0 and var field) values.Add("fieldID=" + field.ToString(CultureInfo.InvariantCulture));
        string raw = target.UrlTemplate;
        int hash = raw.IndexOf('#'); string suffix = hash < 0 ? "" : raw[hash..]; if (hash >= 0) raw = raw[..hash];
        string result = raw + (raw.Contains('?') ? "&" : "?") + string.Join('&', values) + suffix;
        if (result.Length > 4096) throw new DocumentContentException("Адрес формы превышает допустимый размер.");
        return new(result, UriKind.Absolute);
    }
}
