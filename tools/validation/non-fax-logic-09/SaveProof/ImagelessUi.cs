using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    private static async Task RunImagelessWindowAsync()
    {
        foreach (bool refused in new[] { false, true })
        {
            string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "DocView-A-ImagelessUI-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root); string journal = Path.Combine(root, "journal"); Directory.CreateDirectory(journal);
            string path = Path.Combine(root, "one.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
            byte[] original = SHA256.HashData(await File.ReadAllBytesAsync(path));
            var target = new AcquisitionTarget(31, null, Guid.NewGuid(), false);
            var port = new ImagelessRecordingPort(target, refused);
            var parent = new Window { Title = "Owned imageless controlled admission", Width = 300, Height = 150 }; parent.Show();
            var source = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid());
            var window = AcquisitionFeatureFactory.Create(parent, source, 7, AcquisitionMode.AddToCurrent, target, port, new FileDeliveryAttemptStore(journal), context: LegacyWorkspaceContext.Scaner);
            var model = (AcquisitionViewModel)window.DataContext;
            try
            {
                window.Show(); await CommandReadyAsync(() => model.Page?.Items.Length == 1 && !model.IsBusy);
                var grid = Descendants(window).OfType<DataGrid>().Single(value => AutomationProperties.GetAutomationId(value) == "B17.Files");
                var row = new DataGridItemAutomationPeer(model.Page!.Items[0], new DataGridAutomationPeer(grid));
                ((ISelectionItemProvider)row.GetPattern(PatternInterface.SelectionItem)!).Select();
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var button = Descendants(window).OfType<Button>().Single(value => AutomationProperties.GetAutomationId(value) == "B17.Import");
                if (!button.IsEnabled) throw new InvalidOperationException("ImagelessRegisteredImportDisabled");
                ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
                await CommandReadyAsync(() => model.ImportReceipt is not null && !model.IsBusy);
                CheckCommand(port.Captured?.Target == target && port.Captured.Mode == AcquisitionMode.AddToCurrent && port.Captured.ActorId == 7 &&
                    port.Captured.Target.ImageId is null && port.HeldSources == 1,
                    "ActualIncomingWindowRegisteredImportRetainsImagelessTarget:" + refused);
                CheckCommand(model.ImportReceipt!.State == (refused ? DeliveryState.Unknown : DeliveryState.Accepted),
                    "ActualIncomingWindowRecordsAcceptedOrUnknownAfterConsumerFence:" + refused);
                CheckCommand(SHA256.HashData(await File.ReadAllBytesAsync(path)).SequenceEqual(original), "ActualIncomingImportPreservesOriginalTiff:" + refused);
            }
            finally
            {
                window.Close(); await CommandReadyAsync(() => !window.IsVisible); parent.Close();
                if (!root.StartsWith(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ImagelessCleanupOutsideOwnTemp");
                Directory.Delete(root, true);
            }
            CheckCommand(!window.IsVisible, "ActualIncomingWindowDrainsBeforeOwnFixtureCleanup:" + refused);
        }
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency) foreach (var nested in Descendants(dependency)) yield return nested;
    }
    private sealed class ImagelessRecordingPort(AcquisitionTarget expected, bool refused) : IAcquisitionSaveConsumer
    {
        internal AcquisitionRequest? Captured; internal int HeldSources;
        public string RecoveryAuthority => "CONTROLLED-NATIVE-NEWIMAGE";
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Captured = request; HeldSources = sources.Length;
            if (request.Target != expected || request.Target.ImageId is not null || request.Mode != AcquisitionMode.AddToCurrent)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            if (refused) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            return ValueTask.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "CONTROLLED-NO-SQL"));
        }
    }
}
