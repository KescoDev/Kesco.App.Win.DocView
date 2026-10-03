using System.Globalization;
using System.Text;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable presentation formatting corresponding to legacy DocDisplay.MakeRepresentation.</summary>
/// <remarks>Used by pinned roots (standard) and link-popup leaves (full with code/description).
/// Original fields are not normalized or mutated; formatting carries no search, permissions or SQL behavior.</remarks>
public static class DocumentCaptionFormatter
{
    /// <summary>Legacy standard title/number/date for a pinned DocumentNode.</summary>
    public static string Standard(DocumentCaptionData data)=>Format(data,false,false,false);
    /// <summary>Legacy full caption: [code] title / type №number от date (description).</summary>
    public static string Full(DocumentCaptionData data)=>Format(data,true,true,true);
    /// <summary>Keeps source fields intact while appending source representation parts once, avoiding database-side UI formatting.</summary>
    private static string Format(DocumentCaptionData data,bool full,bool code,bool description)
    {
        var result=new StringBuilder();
        void Add(string text){if(text.Length==0)return;if(result.Length>0&&!char.IsWhiteSpace(result[^1]))result.Append(' ');result.Append(text);}
        if(code)Add("["+data.DocumentId.ToString(CultureInfo.InvariantCulture)+"]");
        Add(data.Title.Length>0?data.Title:data.TypeName);
        if(full&&data.Title.Length>0&&data.TypeName.Length>0&&data.Title!=data.TypeName)Add("/ "+data.TypeName);
        if(data.Number.Length>0)Add("№"+data.Number);
        if(data.DocumentDate is {} date)Add("от "+date.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture));
        if(description&&data.Description.Length>0)Add("("+data.Description+")");
        return result.ToString();
    }
}
