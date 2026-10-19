namespace DocView.Application;

/// <summary>Исходная предпосылка LogPrint одного изображения, а не аудит Download и не квитанция физической печати.</summary>
public interface IPrintBusinessAudit
{
    /// <summary>Записывает только исходные столбцы изображения, компьютера, принтера и причины до фактической отправки.</summary>
    ValueTask<int> CreateAsync(int imageId, string computerName, string printer, string reason, CancellationToken token);
}
