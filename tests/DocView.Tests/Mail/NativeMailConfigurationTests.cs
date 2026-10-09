using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Mail;

public sealed class NativeMailConfigurationTests
{
    [Fact]
    public void DisabledDoesNotReadEndpointOrGuessScope() => Assert.Null(NativeMailConfiguration.Read(name =>
        name == "DOCVIEW_EWS_ENABLED" ? null : throw new InvalidOperationException("Must not inspect disabled values."), 1));
    [Theory]
    [InlineData("DOCVIEW_EWS_ENDPOINT", "http://ews.example.invalid/EWS/Exchange.asmx")]
    [InlineData("DOCVIEW_EWS_SENT_FOLDER_ID", "")]
    [InlineData("DOCVIEW_EWS_FOLDER_IDS", "inbox")]
    [InlineData("DOCVIEW_EWS_SENDERS", "invalid")]
    [InlineData("DOCVIEW_EWS_SERVER_VERSION", "Exchange2007")]
    public void InvalidExplicitScopeRefusesWithoutLeakingItsValues(string key, string value)
    {
        var values = Values(); values[key] = value;
        var refusal = Assert.Throws<DeliveryRefusalException>(() => NativeMailConfiguration.Read(name => values.GetValueOrDefault(name), 1));
        Assert.Equal(DeliveryIssue.Invalid, refusal.Issue); Assert.DoesNotContain(value.Length > 0 ? value : "private", refusal.Message);
    }
    [Fact]
    public void ActualAuthorizedFoldersAndVersionArePreservedAndResponsesOptIn()
    {
        var values = Values(); var options = NativeMailConfiguration.Read(name => values.GetValueOrDefault(name), 7)!;
        Assert.Equal(7, options.ActorId); Assert.Equal("sent", options.SentFolderId); Assert.Equal(["sent", "inbox"], options.FolderIds.ToArray());
        Assert.Equal("Exchange2010_SP1", options.ServerVersion); Assert.False(options.AllowResponses);
        values["DOCVIEW_EWS_SERVER_VERSION"] = "Exchange2013"; values["DOCVIEW_EWS_RESPONSES_ENABLED"] = "1";
        options = NativeMailConfiguration.Read(name => values.GetValueOrDefault(name), 7)!;
        Assert.Equal("Exchange2013", options.ServerVersion); Assert.True(options.AllowResponses);
    }
    private static Dictionary<string, string> Values() => new()
    {
        ["DOCVIEW_EWS_ENABLED"] = "1",
        ["DOCVIEW_EWS_ENDPOINT"] = "https://ews.example.invalid/EWS/Exchange.asmx",
        ["DOCVIEW_EWS_MAILBOX"] = "mailbox@example.invalid",
        ["DOCVIEW_EWS_SENT_FOLDER_ID"] = "sent",
        ["DOCVIEW_EWS_FOLDER_IDS"] = "sent|inbox",
        ["DOCVIEW_EWS_SENDERS"] = "sender@example.invalid"
    };
}
