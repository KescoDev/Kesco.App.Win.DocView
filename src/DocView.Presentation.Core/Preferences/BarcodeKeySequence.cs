using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Принадлежащая владельцу явно включаемая последовательность точки, цифр и Enter с исходным пределом бездействия 50 мс.</summary>
/// <remarks>No timer, hook, IO or global input. The presentation owner resets on deactivation/editing/shutdown.</remarks>
public sealed class BarcodeKeySequence(TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private string? digits;
    private long last;
    /// <summary>Отбрасывает незавершённую последовательность без запуска поиска.</summary>
    public void Reset() => digits = null;
    /// <summary>Возвращает один положительный ограниченный идентификатор по Enter; весь другой ввод только меняет пассивное состояние.</summary>
    public bool Accept(char key, out int documentId)
    {
        documentId = 0;
        long now = time.GetTimestamp();
        if (digits is not null && time.GetElapsedTime(last,now) >= TimeSpan.FromMilliseconds(50)) Reset();
        if (key == '.') { digits = ""; last = now; return false; }
        if (digits is null) return false;
        if (key is >= '0' and <= '9' && digits.Length < 10) { digits += key; last = now; return false; }
        string value = digits; Reset();
        return key == '\r' && int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out documentId) && documentId > 0;
    }
}
