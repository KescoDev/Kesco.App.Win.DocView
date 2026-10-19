namespace DocView.Application;

/// <summary>Публикует запрошенное вложение из закрытого промежуточного хранения только после завершения разрешённого копирования.</summary>
/// <remarks>The destination comes from an explicit save dialog. No overwrite, launch, remote path, or partial
/// file publication is implied. Implementations own and remove their private staging on cancellation/refusal.</remarks>
public interface IMailAttachmentPublisher
{
    /// <summary>Копирует через ограниченный поток только для записи, затем атомарно публикует новый локальный файл.</summary>
    ValueTask PublishAsync(string destination, Func<Stream, CancellationToken, ValueTask<long>> copy, CancellationToken token);
}
