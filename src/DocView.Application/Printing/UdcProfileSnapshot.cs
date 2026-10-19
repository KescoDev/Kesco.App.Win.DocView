namespace DocView.Application;

/// <summary>Read-only native UDC v6 profile observation; inspection alone cannot authorize a callback or profile mutation.</summary>
public sealed record UdcProfileSnapshot(double Version, int ResolutionX, int ResolutionY, int Format,
    string FolderPattern, string FilePattern, bool Overwrite, string CallbackApplication, string CallbackArguments,
    int LocationMode = -1, int PostProcessingMode = -1)
{
    /// <summary>Profile strings are private configuration, excluded from diagnostics.</summary>
    public override string ToString() => nameof(UdcProfileSnapshot);
    /// <summary>Bounds the observed COM values; enum meanings and permitted callback route remain source-backed configuration.</summary>
    public bool IsValid() => double.IsFinite(Version) && Version >= 6 && ResolutionX is > 0 and <= 2400 && ResolutionY is > 0 and <= 2400 &&
        FolderPattern is { Length: > 0 and <= 1024 } && FilePattern is { Length: > 0 and <= 1024 } &&
        CallbackApplication is { Length: <= 1024 } && CallbackArguments is { Length: <= 2048 };
}
