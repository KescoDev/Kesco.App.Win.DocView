using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class LocalImageFileProperties60Tests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "docview-properties60-" + Guid.NewGuid().ToString("N"));
    public LocalImageFileProperties60Tests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, recursive: true);
    private async Task<LocalImageFileFacts60> Create()
    {
        string path = Path.Combine(directory, "Scan_20261014123456.tif");
        await File.WriteAllTextAsync(path, "private synthetic fixture");
        return await LocalImageFileProperties60.ReadAsync(path, default);
    }
    [Fact]
    public async Task RenamePreservesLegacyTimestampAndFileContent()
    {
        var source = await Create();
        string target = await LocalImageFileProperties60.RenameScanAsync(source, "Описание", default);
        Assert.Equal("Описание_20261014123456.tif", Path.GetFileName(target));
        Assert.False(File.Exists(source.Path)); Assert.Equal("private synthetic fixture", await File.ReadAllTextAsync(target));
    }
    [Fact]
    public async Task ExistingDestinationIsNeverOverwritten()
    {
        var source = await Create(); string target = Path.Combine(directory, "Other_20261014123456.tif");
        await File.WriteAllTextAsync(target, "existing");
        await Assert.ThrowsAsync<IOException>(() => LocalImageFileProperties60.RenameScanAsync(source, "Other", default));
        Assert.True(File.Exists(source.Path)); Assert.Equal("existing", await File.ReadAllTextAsync(target));
    }
    [Fact]
    public async Task ChangedSourceAndPathCharactersAreRejected()
    {
        var source = await Create(); await File.AppendAllTextAsync(source.Path, "changed");
        await Assert.ThrowsAsync<IOException>(() => LocalImageFileProperties60.RenameScanAsync(source, "Other", default));
        Assert.Throws<ArgumentException>(() => LocalImageFileProperties60.ScanRenameTarget(source, "../Other"));
        Assert.True(File.Exists(source.Path));
    }
}
