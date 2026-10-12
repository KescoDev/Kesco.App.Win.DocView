using DocView.Browser.Contracts;

namespace DocView.Tests;

public sealed class Forms50ProtocolTests
{
    [Fact]
    public async Task DesktopCursorHasNoNavigationAuthorityAndRoundTripsExplicitState()
    {
        var cursor = new BrowserCommand(BrowserProtocol.Version, Guid.NewGuid(), BrowserCommandKind.DesktopCursor, DesktopWaiting: true);
        cursor.Validate();
        using var pipe = new MemoryStream(); await BrowserProtocol.WriteAsync(pipe, cursor, default); pipe.Position = 0;
        Assert.Equal(cursor, await BrowserProtocol.ReadAsync<BrowserCommand>(pipe, default));
        Assert.Throws<InvalidDataException>(() => (cursor with { DesktopWaiting = null }).Validate());
        Assert.Throws<InvalidDataException>(() => (cursor with { Kind = BrowserCommandKind.Focus }).Validate());
    }
    [Fact]
    public async Task NavigationAcceptanceAndDocumentCompletionRoundTripIndependently()
    {
        Guid navigation = Guid.NewGuid();
        using var pipe = new MemoryStream();
        await BrowserProtocol.WriteAsync(pipe, new BrowserNotice(BrowserProtocol.Version, navigation, BrowserState.Ready, "NavigationAccepted"), default);
        await BrowserProtocol.WriteAsync(pipe, new BrowserNotice(BrowserProtocol.Version, Guid.Empty, BrowserState.Loaded, NavigationId: navigation), default);
        pipe.Position = 0;
        var accepted = await BrowserProtocol.ReadAsync<BrowserNotice>(pipe, default);
        var loaded = await BrowserProtocol.ReadAsync<BrowserNotice>(pipe, default);
        accepted!.Validate(); loaded!.Validate();
        Assert.Equal(navigation, accepted.CommandId); Assert.Equal(BrowserState.Ready, accepted.State);
        Assert.Equal(Guid.Empty, loaded.CommandId); Assert.Equal(navigation, loaded.NavigationId);
        Assert.Equal(BrowserState.Loaded, loaded.State);
    }
    [Fact]
    public async Task NativeErrorDiagnosticsKeepScalarDetailsAndRejectOversizedFrames()
    {
        var notice = new BrowserNotice(BrowserProtocol.Version, Guid.Empty, BrowserState.Ready,
            Diagnostic: new("ScriptError", Guid.NewGuid(), "http://127.0.0.1/script.js", true, "fixture failure", 404, 19));
        notice.Validate();
        using var pipe = new MemoryStream(); await BrowserProtocol.WriteAsync(pipe, notice, default); pipe.Position = 0;
        Assert.Equal(notice, await BrowserProtocol.ReadAsync<BrowserNotice>(pipe, default));
        Assert.Throws<InvalidDataException>(() => (notice with { Diagnostic = notice.Diagnostic! with { Reason = new string('x', 2049) } }).Validate());
        Assert.Throws<InvalidDataException>(() => (notice with { Version = 1 }).Validate());
    }
}
