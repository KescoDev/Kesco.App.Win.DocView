using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class SignatureEmployeeLinkTests
{
    [Fact]
    public async Task OnlyVisibleRowIdentityRoutesAndClosingCancelsAndJoinsProfileOwner()
    {
        var content = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(content.Catalog);
        await using var fixture = new DocumentActionViewModelTests.Fixture();
        fixture.SignatureStore.Current = fixture.SignatureStore.Current with
        { Rows = [new(-1, 1, 1, DateTime.UnixEpoch, null, "Creator", "Actor", "Actor", false)] };
        var entered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously); bool canceled = false;
        await using var panel = new DocumentSignaturePanelViewModel(preview, () => 1, (scope, employee) =>
        { fixture.SignatureStore.Current = fixture.SignatureStore.Current with { Scope = scope }; return fixture.Signatures(); },
            NullLogger<DocumentSignaturePanelViewModel>.Instance, openEmployee: async (id, token) =>
            {
                entered.TrySetResult(id);
                try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { canceled = true; throw; }
            });
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details()); panel.SetVisible(true);
        Assert.True(panel.OpenEmployeeCommand.CanExecute(1)); Assert.False(panel.OpenEmployeeCommand.CanExecute(999));
        var opened = panel.OpenEmployeeCommand.ExecuteAsync(1);
        Assert.Equal(1, await entered.Task.WaitAsync(TimeSpan.FromSeconds(2)));
        await panel.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); await opened;
        Assert.True(canceled); Assert.False(panel.OpenEmployeeCommand.CanExecute(1)); Assert.Equal(0, fixture.SignatureStore.Adds);
    }
}
