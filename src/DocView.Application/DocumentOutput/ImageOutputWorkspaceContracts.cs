using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>One admitted image and its independent output editor, or an explicitly visible admission refusal.</summary>
public sealed record ImageOutputWorkspaceItem(OutputSelectionItem Initial, OutputEditingOwner? Editor, string DocumentCaption, string Refusal)
{
    /// <summary>Stable document membership, independent of captions, output names and editor revisions.</summary>
    public OutputDocumentIdentity DocumentIdentity => OutputDocumentIdentity.From(Initial.CapturedFacts.Source);
}

/// <summary>Archive documents and explicitly registered local files occupy separate identity namespaces.</summary>
public sealed record OutputDocumentIdentity(int? ArchiveDocumentId, Guid? LocalRegistrationId)
{
    /// <summary>All images of one archive document share a group; each local registration owns its own group.</summary>
    public static OutputDocumentIdentity From(OutputSource source) => source switch
    {
        ArchiveOutputSource archive => new(archive.DocumentId, null),
        LocalOutputSource local => new(null, local.RegistrationId),
        _ => throw new ArgumentException("A known output source is required.", nameof(source))
    };
}

/// <summary>Shared image selection and private editing lifetime for Email and Disk release.</summary>
public interface IImageOutputWorkspace : IMailPreparation, IAsyncDisposable
{
    /// <summary>One original immutable source inventory; refused rows remain visible.</summary>
    IReadOnlyList<ImageOutputWorkspaceItem> Items { get; }
    /// <summary>Explicitly rejected documents with unavailable image metadata; no fake image identity is created.</summary>
    IReadOnlyList<string> Refusals { get; }
    /// <summary>Adds explicitly selected archive documents, checking their independent transport right.</summary>
    Task AddArchiveAsync(DocumentReadContext origin, ImmutableArray<int> documents, int? selectedImage, OutputTransport mode, CancellationToken token);
    /// <summary>Adds an actual registered file with its original local provenance.</summary>
    Task AddLocalAsync(EditingImportSelection source, string name, OutputLocalProvenance provenance, CancellationToken token);
    /// <summary>Seals a selection produced from this workspace's current output drafts; transport can execute only this capture.</summary>
    Task SealAsync(OutputSelection selection, CancellationToken token, bool confirmedWithoutAttachments = false);
    /// <summary>Validates and retains a destination before freezing edits or entering any audit/publication attempt.</summary>
    Task PrepareDestinationAsync(string directory, OutputSelection selection, DiskOutputCollisionIntent collision, CancellationToken token);
    /// <summary>Executes the sealed Download selection through the existing audited guarded publisher.</summary>
    Task<DiskOutputBatchResult> SaveAsync(string directory, DiskOutputCollisionIntent collision, CancellationToken token);
}
