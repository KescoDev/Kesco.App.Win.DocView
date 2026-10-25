using System.IO;
using System.Windows;
using System.Windows.Controls;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task RunSave65CancelRaceAsync()
    {
        string sourcePath = Path.Combine(root, "authored-race.tif"), work = Path.Combine(root, "work");
        FixtureCorpus.WriteTiff(sourcePath, 64, 96, 2); string originalHash = Hash(sourcePath);
        await using var provider = new ProcessEditingArtifactProvider(work, worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        using var source = provider.RegisterImport(sourcePath);
        var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "race-fixture", NullLoggerFactory.Instance);
        await workspace.AddLocalAsync(source.Selection, "Authored", OutputLocalProvenance.FreeFile, default);
        var type = Wpf.GetType("DocView.Presentation.Wpf.DocumentSaveSourceReviewWindow", true)!;
        var window = (Window)Activator.CreateInstance(type, Instance, null, [workspace, provider, NullLoggerFactory.Instance], null)!;
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<Task> observe = () => { reached.TrySetResult(); return release.Task; };
        type.GetProperty("BeforePublish", Instance)!.SetValue(window, observe);
        var pending = (Task)type.GetMethod("ShowAsync", Instance)!.Invoke(window, null)!;
        try
        {
            var row = (ImageOutputRow)type.GetField("row", Instance)!.GetValue(window)!;
            await Wait(() => row.Editor is { CanEdit: true, IsBusy: false }); await Settle(window);
            await Click(window, "Save.SourceReview.Accept");
            try { await reached.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
            catch
            {
                Capture(window, "save65-cancel-race-setup-failure.png");
                throw new InvalidOperationException("Capture barrier not reached: " + Find<TextBlock>(window, "Save.SourceReview.Status").Text);
            }
            Check(!Find<ComboBox>(window, "Save.SourceReview.PageMode").IsEnabled && !Find<FrameworkElement>(window, "Editor.Surface").IsEnabled,
                "Save65:CancelRace:SnapshotReadyAndReviewInputsFrozen");
            window.Close(); release.TrySetResult(); await pending.WaitAsync(TimeSpan.FromSeconds(30));
            Check(type.GetProperty("Result", Instance)!.GetValue(window) is null,
                "Save65:CancelRace:OwnerCloseBeforePublishCannotAcceptFinishedSnapshot");
            Check(Hash(sourcePath) == originalHash, "Save65:CancelRace:OriginalUnchanged");
            Check(!Directory.EnumerateFiles(work, "*.tif", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(work, "*.pdf", SearchOption.AllDirectories)).Any(),
                "Save65:CancelRace:PrivateImageFilesDrainedAfterRejectedCapture");
        }
        finally
        {
            release.TrySetResult();
            await (Task)type.GetMethod("CloseOwnedAsync", Instance)!.Invoke(window, null)!;
            if (type.GetProperty("Result", Instance)!.GetValue(window) is LocalEditorDocumentSaveImport unexpected) await unexpected.DisposeAsync();
        }
    }
}
