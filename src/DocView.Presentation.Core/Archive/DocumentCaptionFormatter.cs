using System.Globalization;
using System.Text;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Переносимое форматирование представления, соответствующее DocDisplay.MakeRepresentation прежней системы.</summary>
/// <remarks>Used by pinned roots (standard) and link-popup leaves (full with code/description).
/// Original fields are not normalized or mutated; formatting carries no search, permissions or SQL behavior.</remarks>
public static class DocumentCaptionFormatter
{
    /// <summary>Стандартные заголовок, номер и дата прежней системы для закреплённого DocumentNode.</summary>
    public static string Standard(DocumentCaptionData data)=>Format(data,false,false,false);
    /// <summary>Полная подпись прежней системы: [код] заголовок / тип, номер, дата (описание).</summary>
    public static string Full(DocumentCaptionData data)=>Format(data,true,true,true);
    /// <summary>Сохраняет исходные поля, однократно добавляя части исходного представления без форматирования интерфейса в базе данных.</summary>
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
