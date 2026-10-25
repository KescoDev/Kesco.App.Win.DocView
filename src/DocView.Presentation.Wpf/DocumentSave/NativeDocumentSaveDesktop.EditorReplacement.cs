using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal sealed partial class NativeDocumentSaveDesktop
{
    /// <summary>Reviews replacement of this editor's exact archived rendition through the ordinary save coordinator.</summary>
    internal Task ShowEditorReplacementAsync(Window owner, DocumentEditorViewModel editor, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed || queueStopped, this);
        if (entry is { IsCompleted: false }) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var capture = editor.CaptureArchiveCopy(false);
        entryCancellation?.Dispose(); entryCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        entry = RunAsync(entryCancellation.Token); return entry;

        async Task RunAsync(CancellationToken ct)
        {
            int actor = await ReadActorAsync(ct);
            var contentReader = new SqlDocumentContentReader(database, Environment.MachineName);
            var access = new DocumentEditingAccessService(new(new SqlDocumentPropertyStore(database), logging.CreateLogger<DocumentPropertyService>()),
                contentReader, logging.CreateLogger<DocumentEditingAccessService>());
            var current = await access.ReadAsync(capture.Key.Origin, capture.Key.Image, ct);
            if (current.Availability != DocumentEditingAvailability.Available || current.Access is not { } baseline)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var source = editor.CaptureArchiveSave(baseline, capture);
            var archives = await repository.DiscoverArchivesAsync(actor, ct);
            if (archives.Count == 0) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var chooser = new NativeSaveArchiveWindow(archives) { Owner = owner };
            await OwnedWindowRequest.ObserveAsync(chooser, chooser.ShowAsync(), ct);
            if (chooser.Selected is not { } selected) return;
            var content = await contentReader.ReadAsync(baseline.Origin, baseline.Image.DocumentId, ct);
            var confirmed = await access.RecheckAsync(baseline, ct);
            if (content is null || confirmed.Availability != DocumentEditingAvailability.Available || confirmed.Access is not { } fresh ||
                editor.State?.Graph.Revision != source.Source.GraphRevision)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var target = new DocumentMergeFacts(baseline.Origin, fresh.Properties, [.. content.Images], content.MainImageId);
            target.Validate();
            var properties = fresh.Properties;
            var request = source.CreateReplacementRequest(Guid.NewGuid(), actor, selected.ArchiveId, target);
            DocumentRenditionSaveWindow? window = null;
            var interaction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, editing.Artifacts.RegisterImport);
            var model = new DocumentRenditionSaveViewModel(request, DocumentSaveBackend.NativeArchive, boundary!, saves!, interaction,
                logging.CreateLogger<DocumentRenditionSaveViewModel>());
            try
            {
                var rows = await directories.ResolveSelectedAsync(properties.Values.TypeId, [.. properties.Persons.Select(person => person.PersonId)], ct);
                window = new(model, target, logging, rows.Types, rows.Persons, nativeDirectories: true, directories: directories) { Owner = owner };
                await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), ct);
            }
            finally { if (window is not null) await window.CloseOwnedAsync(); else await model.DisposeAsync(); }
        }
    }
}
