using DocView.Browser.Contracts;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class LegacyCookieSelectionTests
{
    private static BrowserBootstrap ValidSession(bool multiple = true)
    {
        var id = Guid.NewGuid();
        return new(id, $"http://127.0.0.1:45000/docview/v1/sessions/{id:D}", new string('A', 64),
            "https://forms.example", new("person", multiple, ""));
    }

    [Fact]
    public void ReadsLegacyEncodedRecordAndUnitSeparatorsWithoutUsingPageCaptions()
    {
        var session = ValidSession();
        var reply = LegacyCookieSelection.Read("other=secret; DlgRez=1; RetVal=12%1F%u0418%u0432%u0430%u043D%1E25%1FSecond%20Name", session, session.Origin);
        Assert.Equal(new[] { 12, 25 }, reply.Ids);
        Assert.Equal("result", reply.Action);
        Assert.Equal(session.SessionId, reply.SessionId);
        Assert.Equal(session.Capability, reply.Capability);
        Assert.DoesNotContain("secret", reply.ToString());
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("RetVal=12%1FName")]
    [InlineData("DlgRez=0; RetVal=12%1FName")] [InlineData("DlgRez=1")]
    [InlineData("DlgRez=1; RetVal=broken")] [InlineData("dlgrez=1; RetVal=12%1FName")]
    public void MissingCancelledOrEmptyReplyDoesNotSelect(string? cookies)
    {
        var session = ValidSession(); var reply = LegacyCookieSelection.Read(cookies, session, session.Origin);
        Assert.Equal("cancel", reply.Action); Assert.Empty(reply.Ids);
    }

    [Fact]
    public void InvalidLegacyRecordsAreSkippedAndDuplicateIdsAreNormalized()
    {
        var session = ValidSession();
        var reply = LegacyCookieSelection.Read("DlgRez=1; RetVal=x%1FInvalid%1E12%1FName%1E12%1FAgain%1E-1%1FInvalid%1E25%1FOther", session, session.Origin);
        Assert.Equal(new[] { 12, 25 }, reply.Ids);
    }

    [Fact]
    public void RejectsForeignOriginOversizedAndWrongCardinalityReplies()
    {
        var session = ValidSession(false);
        Assert.Throws<InvalidDataException>(() => LegacyCookieSelection.Read("DlgRez=1; RetVal=1%1FA%1E2%1FB", session, session.Origin));
        Assert.Throws<InvalidDataException>(() => LegacyCookieSelection.Read("DlgRez=1; RetVal=1%1FA", session, "https://other.example"));
        Assert.Throws<InvalidDataException>(() => LegacyCookieSelection.Read(new string('x', BrowserProtocol.MaxBytes + 1), session, session.Origin));
    }

    [Fact]
    public async Task LegacyCookieSessionNeedsNoHttpPortAndReauthorizesReturnedIds()
    {
        var validator = new SimulatedWebSelectionValidator([12, 25], [12, 25], (_, _) => Task.FromResult(true));
        await using var runtime = new DesktopWebSelectionRuntime(new(new HashSet<string> { "https://forms.example" }, null), validator, NullLoggerFactory.Instance);
        Assert.True(await runtime.StartAsync());
        var session = runtime.Broker.Create(new(LookupKind.Person, true, 1));
        await using var endpoint = runtime.Register(session, new Uri("https://forms.example/selector"));
        Assert.True(endpoint.CookieResponseOnly); Assert.Equal("about", endpoint.CallbackUri.Scheme);
        var bootstrap = new BrowserBootstrap(session.Id, "", endpoint.Capability, endpoint.Origin, new("person", true, ""), CookieResponseOnly: true);
        bootstrap.Validate();
        var proposal = LegacyCookieSelection.Read("DlgRez=1; RetVal=12%1FName%1E25%1FOther", bootstrap, endpoint.Origin);
        var result = await endpoint.SubmitEmbeddedAsync(proposal.SessionId, proposal.Origin, proposal.Capability,
            LookupKind.Person, proposal.Ids, false, default);
        Assert.Equal(DocView.Application.WebSelectionState.Completed, result.State);
        Assert.Equal(new[] { 12, 25 }, (await session.WaitAsync(default)).Ids);
        await endpoint.DisposeAsync();
        var late = await endpoint.SubmitEmbeddedAsync(proposal.SessionId, proposal.Origin, proposal.Capability,
            LookupKind.Person, proposal.Ids, false, default);
        Assert.Equal(DocView.Application.WebSelectionState.Cancelled, late.State);
    }
}
