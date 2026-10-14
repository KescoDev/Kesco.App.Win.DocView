using System.Text.Json.Nodes;
using DocView.Infrastructure;

namespace DocView.Tests.RuntimeSettings;

public sealed class InterfaceAppearanceSettingsTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "docview-appearance-" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { if (File.Exists(path)) File.Delete(path); }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"UserInterface\":{\"Variant\":\"Unknown\"}}")]
    [InlineData("{\"UserInterface\":{\"Variant\":1}}")]
    [InlineData("{\"UserInterface\":\"invalid\"}")]
    [InlineData("{broken")]
    public void MissingOrInvalidValueUsesLegacy(string json)
    {
        Assert.Equal(InterfaceVariant.Legacy, InterfaceAppearanceSettings.Load(path));
        File.WriteAllText(path, json);
        Assert.Equal(InterfaceVariant.Legacy, InterfaceAppearanceSettings.Load(path));
    }

    [Theory]
    [InlineData(InterfaceVariant.Light)]
    [InlineData(InterfaceVariant.Dark)]
    [InlineData(InterfaceVariant.Legacy)]
    public void RoundTripPreservesOtherSettings(InterfaceVariant variant)
    {
        File.WriteAllText(path, "{\"DocumentView\":{\"FullPageCacheEnabled\":false},\"Logging\":{\"Sample\":17},\"UserInterface\":{\"FutureProperty\":true}}");
        InterfaceAppearanceSettings.Save(path, variant);
        Assert.Equal(variant, InterfaceAppearanceSettings.Load(path));
        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.False(saved["DocumentView"]!["FullPageCacheEnabled"]!.GetValue<bool>());
        Assert.Equal(17, saved["Logging"]!["Sample"]!.GetValue<int>());
        Assert.True(saved["UserInterface"]!["FutureProperty"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{\"UserInterface\":false}")]
    public void SaveDoesNotOverwriteMalformedConfiguration(string json)
    {
        File.WriteAllText(path, json);
        Assert.ThrowsAny<Exception>(() => InterfaceAppearanceSettings.Save(path, InterfaceVariant.Dark));
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void LockedConfigurationCannotBeReplaced()
    {
        File.WriteAllText(path, "{}");
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.ThrowsAny<IOException>(() => InterfaceAppearanceSettings.Save(path, InterfaceVariant.Dark));
        Assert.Equal("{}", File.ReadAllText(path));
    }

    [Fact]
    public void OversizedConfigurationIsNotTruncated()
    {
        string json = "{\"Future\":\"" + new string('a', 66000) + "\"}";
        File.WriteAllText(path, json);
        Assert.Equal(InterfaceVariant.Legacy, InterfaceAppearanceSettings.Load(path));
        Assert.Throws<InvalidDataException>(() => InterfaceAppearanceSettings.Save(path, InterfaceVariant.Dark));
        Assert.Equal(json, File.ReadAllText(path));
    }
}
