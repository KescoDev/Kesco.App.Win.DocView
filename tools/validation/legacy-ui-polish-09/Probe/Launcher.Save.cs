using System.Collections.Immutable;
using System.Reflection;
using System.IO;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.UiUnification.Probe;

internal static partial class Launcher
{
    private static T Refuse<T>() where T : class => DispatchProxy.Create<T, RefusingVisualPort>();

    // An empty coordinator is real. Every technical effect port refuses access;
    // this proof never dispatches a save and disposal only drains its empty queue.
    private static DocumentSaveCoordinator EmptySaves() => Own(new DocumentSaveCoordinator(
        Refuse<IDocumentSaveAdmission>(), Refuse<IDocumentSavePreparation>(), Refuse<IDocumentSaveStaging>(),
        Refuse<IDocumentSaveJournal>(), Refuse<IDocumentSaveServer>(), Refuse<IDocumentSaveFinalization>(),
        Refuse<IDocumentSaveFollowUps>(), NullLogger<DocumentSaveCoordinator>.Instance));

    private static DocumentMergeFacts SaveFacts()
    {
        var now = new DateTime(2026,10,10,12,0,0,DateTimeKind.Utc);
        var props = new DocumentPropertySnapshot(11,1,new(1,"Synthetic","001",new(2026,10,1),false,"Synthetic description"),now,
            1,1,now,now,[new(1,1,0,1,now,false)],[],false,true,0,DocumentPropertyFields.All);
        return new(new SimulatorDocumentContext(Guid.NewGuid(),1),props,
            [new(12,11,now,1,now,1,0,now,1,"PDF",3,128,null,"")],12);
    }

    private static async Task SaveCases()
    {
        var coordinator = EmptySaves(); var reads = new CreationReads();
        var services = new DocumentSaveDialogServices(new(reads,NullLogger<DocumentCreationTypeService>.Instance));
        var input = new DocumentPropertyDraft(new(1,"Synthetic document","001",new(2026,10,1),false,""),true,false,[1,2]);
        var model = Own(new DocumentSaveViewModel(new(reads,NullLogger<DocumentCreationReviewService>.Instance),coordinator,
            new SaveNoEffects(),1,1,new WorkDocumentContext(new(1)),DocumentSaveBackend.NativeArchive,input,services,
            NullLogger<DocumentSaveViewModel>.Instance));
        await model.LoadDefaultsCommand.ExecuteAsync();
        IReadOnlyList<LookupEntry> types=[new(1,"Synthetic document type")], persons=[new(1,"Synthetic person one"),new(2,"Synthetic person two")], storages=[new(1,"Synthetic storage")];
        await Case("save-requisites", "DocumentSaveWindow",model,NullLoggerFactory.Instance,types,persons,storages,true,null);
        // The view owns model teardown, so the expanded view receives another independent VM.
        var expanded = Own(new DocumentSaveViewModel(new(reads,NullLogger<DocumentCreationReviewService>.Instance),coordinator,
            new SaveNoEffects(),1,1,new WorkDocumentContext(new(1)),DocumentSaveBackend.NativeArchive,input,services,
            NullLogger<DocumentSaveViewModel>.Instance));
        await expanded.LoadDefaultsCommand.ExecuteAsync(); await expanded.ReviewRequisitesCommand.ExecuteAsync();
        if(!expanded.RequisitesAccepted) throw new InvalidOperationException("Synthetic review did not expand.");
        await Case("save-expanded", "DocumentSaveWindow",expanded,NullLoggerFactory.Instance,types,persons,storages,true,null);
        var completion = Own(new DocumentSaveCompletionViewModel(Guid.NewGuid(),coordinator,Refuse<IDocumentSaveCompletionInteraction>(),NullLogger<DocumentSaveCompletionViewModel>.Instance));
        await Case("recovery-idle", "DocumentSaveRecoveryWindow",completion,NullLoggerFactory.Instance);
        var unknownId=Guid.NewGuid();
        var unknown=new DocumentSaveResult(unknownId,DocumentSaveOutcome.OutcomeUnknown,DocumentSavePhase.DispatchIntent,null,
            DocumentSaveRequiredSteps.PropertiesAndPersons,DocumentSaveRequiredSteps.None,DocumentSaveIssue.DependencyFailed,[]);
        var recovery=Own(new DocumentSaveCompletionViewModel(unknownId,coordinator,Refuse<IDocumentSaveCompletionInteraction>(),NullLogger<DocumentSaveCompletionViewModel>.Instance,unknown));
        await Case("recovery-unknown", "DocumentSaveRecoveryWindow",recovery,NullLoggerFactory.Instance);
        var facts=SaveFacts();
        foreach(var kind in new[]{DocumentArchiveReviewKind.DocumentDelete,DocumentArchiveReviewKind.ElectronicFormDelete})
        {
            var review=Own(new DocumentArchiveReviewViewModel(kind,facts,null,Refuse<IDocumentSaveTargetCatalog>(),Refuse<IDocumentArchiveReviewInteraction>(),NullLoggerFactory.Instance));
            await Case("archive-"+kind,"DocumentArchiveReviewWindow",review,NullLoggerFactory.Instance);
        }
        var second=facts with { Properties=facts.Properties with { DocumentId=21 },Images=[facts.Images[0] with {DocumentId=21,ImageId=22}],MainImageId=22 };
        var merge=Own(new DocumentArchiveReviewViewModel(DocumentArchiveReviewKind.Merge,facts,second,Refuse<IDocumentSaveTargetCatalog>(),Refuse<IDocumentArchiveReviewInteraction>(),NullLoggerFactory.Instance));
        await Case("archive-merge", "DocumentArchiveReviewWindow",merge,NullLoggerFactory.Instance);
        var nativeFacts = facts with { Origin = new WorkDocumentContext(new(1)) };
        var nativeFixture = new UnknownArchiveFixture(nativeFacts);
        var unknownReview = Own(new DocumentArchiveReviewViewModel(DocumentArchiveReviewKind.DocumentDelete,
            nativeFacts, null, null, nativeFixture, NullLoggerFactory.Instance, nativeFixture));
        await unknownReview.ConfirmCommand.ExecuteAsync();
        if (unknownReview.Outcome != DocumentArchiveReviewOutcome.OutcomeUnknown || nativeFixture.Dispatches != 1 ||
            unknownReview.ConfirmCommand.CanExecute(null) || !unknownReview.RecoverCommand.CanExecute(null))
            throw new InvalidDataException("Unknown archive recovery fixture failed.");
        await Case("archive-native-unknown-long", "DocumentArchiveReviewWindow", unknownReview, NullLoggerFactory.Instance);
        System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "archive-unknown-receipt.json"),
            System.Text.Json.JsonSerializer.Serialize(new { NativeAuthorityShape = true, PhysicalSql = false, nativeFixture.Dispatches,
                ConfirmEnabled = unknownReview.ConfirmCommand.CanExecute(null), Outcome = unknownReview.Outcome?.ToString() }));
        var target=Own(new DocumentSaveTargetViewModel(Refuse<IDocumentSaveTargetCatalog>(),(SimulatorDocumentContext)facts.Origin,NullLogger<DocumentSaveTargetViewModel>.Instance));
        await Case("target-unavailable","DocumentSaveTargetWindow",target,NullLoggerFactory.Instance);
        var remainders=Own(new DocumentSaveRemainders(Refuse<IDocumentSaveJournal>(),NullLogger<DocumentSaveRemainders>.Instance));
        var remainder=Own(new DocumentSaveRemainderViewModel(Guid.NewGuid(),remainders,NullLogger<DocumentSaveRemainderViewModel>.Instance));
        await Case("remainder-unavailable","DocumentSaveRemainderWindow",remainder,NullLoggerFactory.Instance);
        var output=Own(new LocalImageDiskOutputViewModel(Refuse<ILocalImageDiskOutput>(),Refuse<ILocalImageDiskOutputInteraction>(),NullLogger.Instance));
        await Case("output-local-empty","LocalImageOutputWindow",output,NullLogger.Instance);
        var archiveOutput=Own(new ArchiveImageDiskOutputViewModel(Refuse<IArchiveImageDiskOutput>(),facts.Origin,[11],null,NullLogger.Instance));
        await Case("output-archive-unavailable","ArchiveImageOutputWindow",archiveOutput,NullLogger.Instance);
        var deleteService=Own(new DocumentImageDeletionService(Refuse<IDocumentImageDeletionBoundary>(),NullLogger<DocumentImageDeletionService>.Instance));
        var delete=Own(new DocumentImageDeletionViewModel(deleteService,new(Guid.NewGuid(),facts,12),Refuse<IDocumentImageDeletionInteraction>(),NullLogger<DocumentImageDeletionViewModel>.Instance));
        await Case("image-delete-disabled","DocumentImageDeletionWindow",delete,NullLoggerFactory.Instance,false);
        using var registration=new VisualRegistration();
        var request=new DocumentSaveRequest(Guid.NewGuid(),1,facts.Origin,facts.Properties,new LocalDocumentSaveSource(registration.Selection),
            new(DocumentSaveMode.NewImage,1,11,null,null,false,null,new(facts.Properties.Values,true,false,[1])),new(EditingOutputFormat.Pdf,[],[]),[],null,[]);
        var rendition=Own(new DocumentRenditionSaveViewModel(request,DocumentSaveBackend.SimulatorArchive,Refuse<IDocumentSaveAdmission>(),coordinator,
            new SaveNoEffects(),NullLogger<DocumentRenditionSaveViewModel>.Instance,null,true));
        await Case("rendition-local-capture","DocumentRenditionSaveWindow",rendition,facts,NullLoggerFactory.Instance,types,persons,false,storages,null);
    }

    private sealed class VisualRegistration : IEditingImportRegistration
    {
        public EditingImportSelection Selection { get; }=new(Guid.NewGuid());
        public void Dispose() { }
    }

    private sealed class CreationReads : IDocumentCreationFactsReader, IDocumentCreationTypeReader
    {
        public Task<DocumentCreationFacts?> ReadAsync(int actor,DocumentPropertyDraft input,CancellationToken token)=>Task.FromResult<DocumentCreationFacts?>(new(input.Values.TypeId,true,true,false));
        public Task<DocumentCreationTypeOptions?> ReadAsync(int actor,int type,CancellationToken token)=>Task.FromResult<DocumentCreationTypeOptions?>(new(type,true,false,false));
    }
    private sealed class SaveNoEffects : IDocumentSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token)=>throw new InvalidOperationException("No file selection in visual proof.");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings,CancellationToken token)=>Task.FromResult(true);
    }
    private sealed class UnknownArchiveFixture(DocumentMergeFacts facts) : INativeArchiveMutationWorkflow, IDocumentArchiveReviewInteraction
    {
        internal int Dispatches;
        public Task<NativeArchiveMutationRequest?> ReadRetainedRequestAsync(Guid operationId, CancellationToken token) => Task.FromResult<NativeArchiveMutationRequest?>(null);
        public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) => Task.FromResult<DocumentMergeFacts?>(facts);
        public Task<NativeArchiveMutationResult> ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token)
        { Dispatches++; return Task.FromResult(new NativeArchiveMutationResult(request.OperationId, NativeArchiveMutationOutcome.Unknown, DocumentSaveIssue.DependencyFailed)); }
        public Task<NativeArchiveMutationResult?> RecoverAsync(Guid operationId, CancellationToken token)
            => Task.FromResult<NativeArchiveMutationResult?>(new(operationId, NativeArchiveMutationOutcome.Unknown, DocumentSaveIssue.DependencyFailed));
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) => Task.FromResult(true);
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token) => Task.FromResult(true);
    }
    public class RefusingVisualPort : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if(method?.Name=="get_Backend")return DocumentSaveBackend.SimulatorArchive;
            if(method?.Name=="DisposeAsync")return ValueTask.CompletedTask;
            if(method?.ReturnType==typeof(bool)&&method.Name.StartsWith("get_",StringComparison.Ordinal))return false;
            throw new InvalidOperationException("Unexpected effect port: "+method?.Name);
        }
    }
}
