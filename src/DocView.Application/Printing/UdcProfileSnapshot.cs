namespace DocView.Application;

/// <summary>Чтение реального профиля UDC v6; один просмотр не разрешает обратный вызов и изменение профиля.</summary>
public sealed record UdcProfileSnapshot(double Version, int ResolutionX, int ResolutionY, int Format,
    string FolderPattern, string FilePattern, bool Overwrite, string CallbackApplication, string CallbackArguments,
    int LocationMode = -1, int PostProcessingMode = -1)
{
    /// <summary>Строки профиля являются закрытой конфигурацией и исключены из диагностики.</summary>
    public override string ToString() => nameof(UdcProfileSnapshot);
    /// <summary>Ограничивает наблюдаемые значения COM; смысл перечислений и допустимый маршрут обратного вызова определяются конфигурацией, подтверждённой источником.</summary>
    public bool IsValid() => double.IsFinite(Version) && Version >= 6 && ResolutionX is > 0 and <= 2400 && ResolutionY is > 0 and <= 2400 &&
        FolderPattern is { Length: > 0 and <= 1024 } && FilePattern is { Length: > 0 and <= 1024 } &&
        CallbackApplication is { Length: <= 1024 } && CallbackArguments is { Length: <= 2048 };
}
