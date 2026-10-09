using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ProfileUpgradeTests
{
    [Theory]
    [InlineData("broken")]
    [InlineData("{\"Version\":99,\"Layout\":{},\"Profiles\":[]}")]
    public async Task Unknown_profile_survives_layout_column_edits_and_owner_close_byte_identically(string source)
    {
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-profile-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(path, source); byte[] before = await File.ReadAllBytesAsync(path);
        var model = new WorkspaceDisplayViewModel(new JsonWorkspaceDisplayStore(path), NullLogger.Instance);
        await model.InitializeAsync(); Assert.False(model.CanPersist);
        model.SetLayout(new(MessagesVisible: false, Window: new(10, 20, 900, 700, false)));
        model.SetProfile(WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work));
        await model.DisposeAsync(); Assert.Equal(before, await File.ReadAllBytesAsync(path)); File.Delete(path);
    }
}
