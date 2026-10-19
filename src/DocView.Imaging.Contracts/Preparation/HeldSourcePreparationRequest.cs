namespace DocView.Imaging.Contracts;

/// <summary>Закрытый запрос рабочего процесса с продублированным в него дескриптором, а не путём источника.</summary>
/// <remarks>The parent retains its original read hold; the worker owns and closes only the duplicate.
/// Handle numbers are process-local capabilities and must never be logged or accepted from UI input.</remarks>
public sealed record HeldSourcePreparationRequest(long SourceHandle, string PreparedPath, string Format, long Bytes, bool AsynchronousSource = false, int Version = 1)
{
    /// <summary>Проверяет ограниченную структуру межпроцессного запроса до обращения к локальному дескриптору рабочего процесса и закрытому результату.</summary>
    public void Validate()
    {
        if (Version != 1 || SourceHandle <= 0 || string.IsNullOrWhiteSpace(PreparedPath) || PreparedPath.Length > 2000 ||
            !Path.IsPathFullyQualified(PreparedPath) || !NativeSourceFormat.IsSupported(Format) ||
            Bytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes)
            throw new ArgumentException("Invalid held-source preparation request.");
    }
    /// <summary>Подавляет раскрытие возможности доступа и пути через случайную диагностику.</summary>
    public override string ToString() => nameof(HeldSourcePreparationRequest);
}
