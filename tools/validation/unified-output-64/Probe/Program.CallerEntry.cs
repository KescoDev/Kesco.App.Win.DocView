using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    // Real full-window menu command and production capture/preparation adapters; only archive ports and mail transport are fixtures.
    private static async Task RunCallerEntryAsync()
    {
        foreach (var mode in new[] { OutputTransport.Download, OutputTransport.Email })
        foreach (bool cancel in new[] { false, true })
        {
            string label = $"CallerEntry:{mode}:{(cancel ? "Cancel" : "Release")}";
            string directory = Path.Combine(root, "caller-entry-" + mode + (cancel ? "-cancel" : "-release"));
            Directory.CreateDirectory(directory);
            var ports = new ArchivePorts(directory) { HasLayers = false }; ports.Initialize();
            string originalHash = Hash(ports.Path);
            var properties = new DocumentPropertyService(new CallerEntryProperties(ports), NullLogger<DocumentPropertyService>.Instance);
            var access = new DocumentEditingAccessService(properties, ports, NullLogger<DocumentEditingAccessService>.Instance);
            var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "work"), worker, ports, NullLogger<ProcessEditingArtifactProvider>.Instance, 1251);
            var factory = new DocumentEditingSessionFactory(access, provider, provider, provider, new Authors(),
                NullLogger<DocumentEditingSessionFactory>.Instance, NullLogger<DocumentEditingSession>.Instance,
                fullPageCacheOptions: new(Enabled: false));
            var owners = new DocumentEditingOwnerRegistry(factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            var owner = (await owners.GetOrOpenAsync(new(ports.Origin, ports.Image), default)).Owner!;
            var view = new CallerEntryLifetime(owner, owners);
            var caller = new DocumentEditorViewModel(view, NullLogger<DocumentEditorViewModel>.Instance);
            Window? full = null; ImageOutputWindow? output = null; Task? command = null;
            ImageOutputViewModel? model = null; MailComposeViewModel? mail = null;
            var transport = new CaptureTransport(directory);
            async Task OpenOutput(DocumentEditorViewModel editor, bool selected, CancellationToken token)
            {
                Check(ReferenceEquals(editor, caller) && selected, label + ":ActualSelectedPagesMenuReachedAdapter");
                var capture = await editor.CaptureArchiveOutputAsync(access, selected, token);
                var admission = new DocumentReleaseAdmission(ports, ports, ports, NullLogger<DocumentReleaseAdmission>.Instance);
                var workspace = new ImageOutputWorkspace(provider, ports, properties, admission, new Authors(), 7, "caller-entry-fixture", NullLoggerFactory.Instance,
                    new FileMailAuditIntentStore(directory, ports), ports);
                if (mode == OutputTransport.Download)
                {
                    var preparation = new EditingDownloadPreparation(capture.Source, capture.Selection);
                    var artifact = await preparation.PrepareAsync(owners, token);
                    await workspace.AddCapturedAsync(capture.Source.Baseline, artifact, preparation,
                        () => editor.IsRevisionCurrent(capture.Source.GraphRevision), true, mode, token);
                }
                else
                {
                    var prepared = new EditorTransportOutputCapture(capture.Source, capture.Selection, mode);
                    var facts = await EditorOutputFactsOwner.OpenAsync(prepared, owners, provider, ports, properties, admission, token);
                    await workspace.AddCapturedAsync(capture.Source.Baseline, facts.Artifact, facts, () => prepared.IsCurrent, true, mode, token);
                }
                // A second private fixture item makes switching exercise real editor detach/reattach.
                string other = Path.Combine(directory, "other.tif"); FixtureCorpus.WriteTiff(other, 72, 100, 2);
                using (var registration = provider.RegisterImport(other))
                    await workspace.AddLocalAsync(registration.Selection, "other", OutputLocalProvenance.ImageFolder, token);
                DeliveryCoordinator? delivery = null;
                if (mode == OutputTransport.Email)
                {
                    delivery = new(new SimulatedDeliveryAttemptStore());
                    mail = new(new(delivery, workspace, transport), 7, [new("sender@example.invalid", "Sender")],
                        [new("recipient@example.invalid", "Recipient")], new(mode, "", [.. workspace.Items.Select(x => x.Initial)]))
                    { Subject = "Unsaved full editor fixture" };
                }
                var owned = delivery;
                model = new(mode, workspace, NullLoggerFactory.Instance, mail, release: owned is null ? null : () => owned.DisposeAsync());
                output = new ImageOutputWindow(model, NullLoggerFactory.Instance) { Owner = full };
                await output.ShowAsync();
            }
            try
            {
                Func<DocumentEditorViewModel, bool, CancellationToken, Task> open = OpenOutput;
                var type = Wpf.GetType("DocView.Presentation.Wpf.DocumentEditorWindow", true)!;
                var constructor = type.GetConstructors(Instance).Single();
                object?[] arguments = new object?[constructor.GetParameters().Length];
                arguments[0] = caller; arguments[1] = NullLoggerFactory.Instance;
                arguments[mode == OutputTransport.Download ? 7 : 8] = open;
                full = (Window)constructor.Invoke(arguments); full.Show();
                await Wait(() => caller.CanEdit); caller.SetSelection([caller.Pages[1].Id]); await Settle(full);
                Check(caller.SelectedPages.SetEquals([caller.Pages[1].Id]), label + ":FullEditorSelectionStableBeforeUnsavedEdit");
                await Click(full, "Editor.RotateRight"); await Settle(full);
                await Wait(() => !caller.RotateClockwiseCommand.IsRunning);
                Check(caller.CanEdit && caller.IsDirty && caller.Pages[1].Transform.QuarterTurns == 1,
                    label + ":FullEditorToolbarCreatedDirtySelectedRevision:" + caller.Status + ":" + caller.RotateClockwiseCommand.Error);
                long revision = caller.State!.Graph.Revision;
                Capture(full, $"caller-entry-{mode}-{cancel}-dirty-full.png");
                var menu = Visuals(full).OfType<FrameworkElement>().Select(x => x.ContextMenu)
                    .Where(x => x is not null).Distinct().Single(x => AutomationProperties.GetAutomationId(x!) == "Editor.PageMenu")!;
                menu.PlacementTarget = Visuals(full).OfType<FrameworkElement>().First(x => ReferenceEquals(x.ContextMenu, menu));
                menu.IsOpen = true; await Settle(full);
                var item = menu.Items.OfType<MenuItem>().SelectMany(x => x.Items.OfType<MenuItem>())
                    .Single(x => AutomationProperties.GetAutomationId(x) == (mode == OutputTransport.Download ? "Editor.DownloadSelected" : "Editor.MailSelected"));
                Check(item.Command is AsyncUiCommand && item.Command.CanExecute(null), label + ":RealFullEditorMenuCommandEnabledForDirtySelection");
                command = ((AsyncUiCommand)item.Command!).ExecuteAsync(); menu.IsOpen = false;
                await Wait(() => output?.IsVisible == true && model?.Items.Count == 2 && model.Items.All(x => x.Editor?.CanEdit == true), 90000);
                Check(ReferenceEquals(output!.Owner, full), label + ":CommonWindowOwnedByFullEditor");
                var row = model!.Items.Single(x => x.Source.Initial.CapturedFacts.Source is ArchiveOutputSource);
                var otherRow = model.Items.Single(x => !ReferenceEquals(x, row)); var copy = row.Editor!;
                Check(copy.Pages.Count == 1 && copy.Pages[0].Geometry.Width == 96 && copy.Pages[0].Geometry.Height == 64 && copy.Pages[0].Transform.QuarterTurns == 0,
                    label + ":UnsavedSelectedRevisionBakedExactlyOnce:" + string.Join(";", copy.Pages.Select(x => $"{x.Geometry.Width}x{x.Geometry.Height}/q{x.Transform.QuarterTurns}")));
                model.Selected = row; Find<TabControl>(output, "Output.Tabs").SelectedIndex = 0; await Settle(output);
                await Click(output, "Editor.RotateRight"); await Wait(() => copy.CanEdit && copy.Pages[0].Transform.QuarterTurns == 1);
                row.Name = "caller-edited";
                model.Selected = otherRow; await Settle(output); model.Selected = row; await Settle(output);
                Check(ReferenceEquals(row.Editor, copy) && copy.Pages[0].Transform.QuarterTurns == 1 && row.Name == "caller-edited", label + ":SwitchItemsRetainsPrivateRevision");
                Capture(output, $"caller-entry-{mode}-{cancel}-private-copy.png");
                if (!cancel)
                {
                    otherRow.Included = false;
                    string target = Path.Combine(directory, "target"); Directory.CreateDirectory(target); model.Directory = target; model.Reason = "fixture unsaved caller proof";
                    Find<TabControl>(output, "Output.Tabs").SelectedIndex = 1; await Settle(output);
                    await Click(output, mode == OutputTransport.Download ? "ArchiveOutput.Save" : "B15.Send");
                    await Wait(() => model.IsSealed && !model.IsBusy, 90000);
                    Check(mode == OutputTransport.Download ? Directory.GetFiles(target).Length == 1 : mail!.Receipt?.State == DeliveryState.Accepted && transport.Sends == 1 && transport.Files.Count == 1,
                        label + ":ActualOutputSucceeded:" + model.Status);
                    string result = mode == OutputTransport.Download ? Directory.GetFiles(target).Single(x => Path.GetFileNameWithoutExtension(x) == "caller-edited") : transport.Files.Single(x => Path.GetFileNameWithoutExtension(x) == "caller-edited");
                    CheckTiff(result, [(64, 96)], label);
                    using var sourceBytes = File.OpenRead(ports.Path); using var resultBytes = File.OpenRead(result);
                    var original = new TiffBitmapDecoder(sourceBytes, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[1];
                    var emitted = new TiffBitmapDecoder(resultBytes, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                    var expected = new TransformedBitmap(original, new RotateTransform(180));
                    byte[] Pixels(BitmapSource bitmap)
                    {
                        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                        byte[] pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4]; converted.CopyPixels(pixels, converted.PixelWidth * 4, 0); return pixels;
                    }
                    Check(Pixels(expected).SequenceEqual(Pixels(emitted)), label + ":ExactSelectedPagePixelsContainCallerAndPrivateRotation");
                    outputs.Add(new { Case = label, Path = result, Sha256 = Hash(result), CallerRevision = revision });
                }
                await output.CloseOwnedAsync(); await command;
                Check(caller.State!.Graph.Revision == revision && caller.IsDirty && caller.Pages[1].Transform.QuarterTurns == 1 && full.IsVisible,
                    label + ":ClosingOutputRetainsOriginalDirtyCallerAndWindow");
                Check(Hash(ports.Path) == originalHash, label + ":ArchiveOriginalUnchanged");
                Check(!cancel || transport.Sends == 0 && ports.DownloadAudits == 0 && ports.MailAudits == 0, label + ":CancelNeverReleasesOrAudits");
            }
            finally
            {
                if (output?.IsVisible == true) await output.CloseOwnedAsync();
                if (command is not null) await command;
                if (full is not null) await (Task)full.GetType().GetMethod("CloseOwnedAsync")!.Invoke(full, null)!;
                else await caller.DisposeAsync();
                await owners.DisposeAsync(); await provider.DisposeAsync();
            }
        }
    }

    private sealed class CallerEntryProperties(ArchivePorts ports) : IDocumentPropertyStore
    {
        public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken token)
            => (await ((IDocumentPropertyStore)ports).ReadAsync(context, id, token))! with { AllowedFields = DocumentPropertyFields.All };
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int id, DocumentPropertyDraft draft, CancellationToken token) => throw new InvalidOperationException("No production write facts");
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token) => throw new InvalidOperationException("No production writes");
    }

    private sealed class CallerEntryLifetime(DocumentEditingOwner owner, DocumentEditingOwnerRegistry registry) : IEditorViewLifetime
    {
        public IDocumentEditingDraftOwner DraftOwner => owner;
        public DocumentEditingSubscription Subscription { get; } = owner.Subscribe();
        public DocumentEditingOwnerKey? ArchiveKey => owner.Key;
        public AcquiredFaxDocumentSaveSource? Acquisition => null;
        public bool IsReleased { get; private set; }
        public async Task<EditingHostDecision> PrepareLeaveAsync(EditingLeaveReason reason, CancellationToken token)
        {
            if (!IsReleased)
            {
                var closed = await registry.CloseAsync(owner.Key, Subscription.Current!.State.Graph.Revision, true, token);
                if (closed.Outcome != EditingRequestOutcome.Closed) return new(false, "Fixture owner refused teardown.");
                IsReleased = true;
            }
            return new(true);
        }
        public Task<EditingHostDecision> PrepareSignatureAsync(CancellationToken token) => Task.FromResult(new EditingHostDecision(false));
        public async ValueTask DisposeAsync() { if (!IsReleased) await PrepareLeaveAsync(EditingLeaveReason.WindowClose, default); await Subscription.DisposeAsync(); }
    }
}
