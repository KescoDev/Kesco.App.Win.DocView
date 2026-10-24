using System.IO;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task RunIdentityModesAsync()
    {
        foreach (var mode in new[] { OutputTransport.Download, OutputTransport.Email })
        {
            string directory = Path.Combine(root, "identity-" + mode); Directory.CreateDirectory(directory);
            var ports = new ArchivePorts(directory); ports.Initialize(); ports.EnableDuplicateCaptions();
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var workspace = new ImageOutputWorkspace(provider, ports, new(ports, NullLogger<DocumentPropertyService>.Instance),
                new(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance), new Authors(), 7, "identity-fixture", NullLoggerFactory.Instance,
                new FileMailAuditIntentStore(directory, ports), ports);
            await workspace.AddArchiveAsync(ports.Origin, [11, 12], null, mode, default);
            await workspace.AddArchiveAsync(ports.Origin, [11, 12], null, mode, default);
            Check(workspace.Items.Count == 4, mode + ":RepeatedArchiveIdentityDoesNotDuplicateImages");
            var localIds = new List<Guid>();
            for (int index = 0; index < 2; index++)
            {
                string folder = Path.Combine(directory, "local-" + index); Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "same.tif"); FixtureCorpus.WriteTiff(path, 64 + index * 16, 96, 2);
                using var registered = provider.RegisterImport(path); localIds.Add(registered.Selection.Id);
                await workspace.AddLocalAsync(registered.Selection, "same.tif", OutputLocalProvenance.ImageFolder, default);
                await workspace.AddLocalAsync(registered.Selection, "same.tif", OutputLocalProvenance.ImageFolder, default);
            }
            Check(workspace.Items.Count == 6, mode + ":SameBasenameDistinctRegistrationsAndSameRegistrationDeduplicated");
            DeliveryCoordinator? delivery = null; MailComposeViewModel? mail = null; var capture = new CaptureTransport(directory);
            if (mode == OutputTransport.Email)
            {
                delivery = new(new SimulatedDeliveryAttemptStore());
                mail = new(new(delivery, workspace, capture), 7, [new("sender@example.invalid", "Sender")], [new("recipient@example.invalid", "Recipient")],
                    new(mode, "", [.. workspace.Items.Select(x => x.Initial)]))
                { Subject = "Duplicate caption identity proof" };
            }
            var owned = delivery; var model = new ImageOutputViewModel(mode, workspace, NullLoggerFactory.Instance, mail, release: owned is null ? null : () => owned.DisposeAsync());
            var window = new ImageOutputWindow(model, NullLoggerFactory.Instance); window.Show();
            try
            {
                await Wait(() => model.Items.Count == 6 && model.Items.All(x => x.Editor?.CanEdit == true)); await Settle(window);
                var tree = Find<TreeView>(window, "Output.Images");
                var groups = tree.Items.Cast<TreeViewItem>().ToArray();
                Check(groups.Length == 4 && groups.Select(x => x.Tag).Distinct().Count() == 4 && groups.Count(x => x.Items.Count == 2) == 2,
                    mode + ":ActualTreeHasSeparateSameCaptionDocumentsAndLocalGroups");
                var archive11 = model.Items.Single(x => x.Source.Initial.CapturedFacts.Source == new ArchiveOutputSource(11, 22));
                var archive12 = model.Items.Single(x => x.Source.Initial.CapturedFacts.Source == new ArchiveOutputSource(12, 24));
                var local1 = model.Items.Single(x => x.DocumentIdentity.LocalRegistrationId == localIds[0]);
                var local2 = model.Items.Single(x => x.DocumentIdentity.LocalRegistrationId == localIds[1]);
                Find<TabControl>(window, "Output.Tabs").SelectedIndex = 0; await Settle(window);
                model.Selected = archive11; await Settle(window); archive11.Name = "archive11"; archive12.Name = "archive12"; local1.Name = "local1"; local2.Name = "local2";
                archive11.Editor!.SetSelection([archive11.Editor.Pages[1].Id]); await Click(window, "Editor.RotateRight");
                await Wait(() => archive11.Editor.CanEdit && archive11.Editor.Pages[1].Transform.QuarterTurns == 1);
                Check(archive12.Editor!.Pages.All(x => x.Transform.QuarterTurns == 0) && local1.Editor!.Pages.All(x => x.Transform.QuarterTurns == 0), mode + ":EditingOneCaptionDoesNotChangeOtherSources");
                model.Selected = archive12; await Settle(window); model.Selected = archive11; await Settle(window);
                Check(archive11.Editor.Pages[1].Transform.QuarterTurns == 1 && archive11.Name == "archive11" && archive12.Name == "archive12", mode + ":SelectionAndRenameRetainSourceEdits");
                model.MoveBefore(local1, null); model.MoveBefore(local2, local1); model.MoveBefore(archive11, local2); model.MoveBefore(archive12, archive11);
                Check(model.Items.Where(x => x.Included).SequenceEqual(new[] { archive12, archive11, local2, local1 }), mode + ":ReorderRetainsExactSourcesAndInclusion");
                string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "source identity proof";
                Find<TabControl>(window, "Output.Tabs").SelectedIndex = 1; await Settle(window); Capture(window, mode + "-identity.png");
                await Wait(() => model.Items.Where(x => x.Included).All(x => x.Editor is { CanEdit: true, State: { } state } editor && editor.IsRevisionCurrent(state.Graph.Revision)));
                await Click(window, mode == OutputTransport.Email ? "B15.Send" : "ArchiveOutput.Save");
                await Wait(() => model.IsBusy || model.IsSealed || model.Status.Length > 0);
                await Wait(() => !model.IsBusy, 90000);
                Check(model.IsSealed, mode + ":IdentitySelectionWasSealed:" + model.Status);
                string[] released = mode == OutputTransport.Email ? capture.Files.ToArray() : Directory.GetFiles(target);
                Check(released.Length == 4 && (mode != OutputTransport.Email || mail!.Receipt?.State == DeliveryState.Accepted), mode + ":ActualMixedSourceReleaseContainsFourFiles:" + model.Status);
                string File(string name) => released.Single(x => Path.GetFileNameWithoutExtension(x) == name);
                CheckTiff(File("archive11"), [(96, 64), (96, 64), (64, 96)], mode + ":IdentityArchive11");
                CheckTiff(File("archive12"), [(64, 96), (64, 96), (64, 96)], mode + ":IdentityArchive12");
                CheckTiff(File("local1"), [(64, 96), (64, 96)], mode + ":IdentityLocal1");
                CheckTiff(File("local2"), [(80, 96), (80, 96)], mode + ":IdentityLocal2");
                Check((mode == OutputTransport.Email ? ports.MailImageIds : ports.DownloadImageIds).SequenceEqual(new[] { 24, 22 }), mode + ":AuditUsesOnlyCorrectOrderedArchiveIdentities");
                if (mode == OutputTransport.Email) Check(capture.Drafts.Single().Attachments.Items.Where(x => x.IsSelected).Select(x => x.CapturedFacts.Source)
                    .SequenceEqual(new OutputSource[] { new ArchiveOutputSource(12, 24), new ArchiveOutputSource(11, 22), new LocalOutputSource(localIds[1], OutputLocalProvenance.ImageFolder), new LocalOutputSource(localIds[0], OutputLocalProvenance.ImageFolder) }), "Email:CapturedAttachmentOrderPreservesAllSourceIdentities");
            }
            finally { await window.CloseOwnedAsync(); await provider.DisposeAsync(); }
        }
    }
}
