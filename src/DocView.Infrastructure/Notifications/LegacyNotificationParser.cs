using System.Globalization;
using System.Text;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Декодирует числовые контракты ASCII закреплённого снимка SQL для условий 11, 12 и 14.</summary>
/// <remarks>Used only at the transport boundary. Rejects unknown/truncated/oversized packets without logging their contents.
/// Image replication condition 15 is a different contract and is not silently treated as a document notification.</remarks>
public static class LegacyNotificationParser
{
    /// <summary>Жёсткий предел протокола; проверенные отправители SQL используют varchar(100) для этих сообщений.</summary>
    public const int MaximumBytes = 256;

    /// <summary>Разбирает заимствованную датаграмму; ссылка на её буфер не выходит из вызова.</summary>
    public static bool TryParse(ReadOnlySpan<byte> packet, out DatabaseNotification? notification)
    {
        notification = null;
        if (packet.Length is 0 or > MaximumBytes) return false;
        foreach (byte b in packet) if (b < 32 || b > 126) return false;
        string[] parts = Encoding.ASCII.GetString(packet).Split('|');
        if (parts.Length == 2)
        {
            if (parts[0] == "11" && parts[1] == "0") { notification = new(DatabaseNotificationKind.WorkRefresh); return true; }
            if (parts[0] == "12" && Id(parts[1], out int fax) && fax >= 0)
            { notification = new(DatabaseNotificationKind.Fax, FolderId: fax); return true; }
            if (parts[0] != "14") return false;
            int end = 0;
            while (end < parts[1].Length && char.IsAsciiDigit(parts[1][end])) end++;
            if (!Id(parts[1][..end], out int document) || document <= 0) return false;
            string flags = parts[1][end..].ToLowerInvariant();
            if (flags.Length > 6 || flags.Any(c => !"deltps".Contains(c))) return false;
            notification = new(DatabaseNotificationKind.Document, DocumentId: document, Action: flags);
            return true;
        }
        if (parts[0] != "11" || parts.Length is < 4 or > 7
            || !Id(parts[1], out int employee) || employee <= 0
            || !Id(parts[2], out int folder) || !Id(parts[3], out int doc)) return false;
        if (parts.Length == 4 && folder >= 0 && doc > 0)
        { notification = new(DatabaseNotificationKind.NewMessage, employee, folder, doc); return true; }
        if (parts.Length < 5) return false;
        string action = parts[4];
        if (action == "r" && parts.Length == 6 && folder >= -1 && doc > 0 && Read(parts[5], out bool read))
        { notification = new(DatabaseNotificationKind.ReadState, employee, folder, doc, action, read); return true; }
        if (action is "d" or "+d" or "-d")
        {
            if (folder < 0 || doc == 0 || doc == int.MinValue || (doc < 0 && action != "-d")) return false;
            bool? isRead = null;
            if (parts.Length == 7 && parts[5] == "r" && Read(parts[6], out bool value)) isRead = value;
            else if (parts.Length != 5) return false;
            notification = new(DatabaseNotificationKind.WorkPlacement, employee, folder, Math.Abs(doc), action, isRead);
            return true;
        }
        if (action is "f" or "+f" or "-f" && parts.Length == 5 && doc == 0
            && folder != 0 && folder != int.MinValue && (folder > 0 || action == "-f"))
        { notification = new(DatabaseNotificationKind.FolderStructure, employee, Math.Abs(folder), Action: action); return true; }
        return false;
    }

    private static bool Id(string text, out int value) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    private static bool Read(string text, out bool value) { value = text == "1"; return text is "0" or "1"; }
}
