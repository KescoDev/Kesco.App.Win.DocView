using System.IO;
using System.Windows;
using System.Windows.Controls;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    // Explicit manual-input suite; never part of the unattended All suite.
    private static async Task RunDragInteractionAsync()
    {
        var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "work"), worker, new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
        var workspace = new ImageOutputWorkspace(provider, null!, null!, null!, new Authors(), 7, "interaction-fixture", NullLoggerFactory.Instance);
        Guid secondId = Guid.Empty;
        foreach (string name in new[] { "first.tif", "second.tif" })
        {
            string path = Path.Combine(root, name); FixtureCorpus.WriteTiff(path, 64, 96, 2);
            using var registration = provider.RegisterImport(path);
            await workspace.AddLocalAsync(registration.Selection, name, OutputLocalProvenance.ImageFolder, default);
            if (name == "second.tif") secondId = registration.Selection.Id;
        }
        var model = new ImageOutputViewModel(OutputTransport.Download, workspace, NullLoggerFactory.Instance);
        var window = new ImageOutputWindow(model, NullLoggerFactory.Instance) { ShowInTaskbar = true, Title = "Output drag interaction proof" };
        window.Show();
        try
        {
            await Wait(() => model.Items.Count == 2 && model.Items.All(x => x.Editor?.CanEdit == true)); await Settle(window);
            var tabs = Find<TabControl>(window, "Output.Tabs"); tabs.SelectedIndex = 1;
            Check(model.Items[0].DocumentIdentity.LocalRegistrationId != secondId, "Interaction:ReadyForRealSecondBeforeFirstDrag");
            await Wait(() => model.Items[0].DocumentIdentity.LocalRegistrationId == secondId, 120000);
            Check(tabs.SelectedIndex == 1, "Interaction:RealMouseDragReordersWithoutSwitchingTab");
            Capture(window, "actual-drag-result.png");
            await Wait(() => tabs.SelectedIndex == 0, 120000);
            Check(model.Selected?.DocumentIdentity.LocalRegistrationId == secondId, "Interaction:SingleClickAfterDragReturnsToCorrectEditor");
            tabs.SelectedIndex = 1; await Settle(window);
            var files = Find<ListBox>(window, "Output.Attachments");
            files.SelectedItem = model.Selected; files.Focus();
            Check(files.SelectedItem is ImageOutputRow, "Interaction:ReadyForRealCtrlDownThenEnter");
            await Wait(() => model.Items[1].DocumentIdentity.LocalRegistrationId == secondId, 120000);
            Check(tabs.SelectedIndex == 1, "Interaction:RealKeyboardMoveRetainsOutputTab");
            await Wait(() => tabs.SelectedIndex == 0, 120000);
            Check(model.Selected?.DocumentIdentity.LocalRegistrationId == secondId, "Interaction:RealEnterReturnsToSameEditor");
        }
        finally { await window.CloseOwnedAsync(); await provider.DisposeAsync(); }
    }
}
