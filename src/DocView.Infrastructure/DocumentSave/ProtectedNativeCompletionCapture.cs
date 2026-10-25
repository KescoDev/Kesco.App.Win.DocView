using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Current-user DPAPI recovery metadata for original native completion, stored only in the existing journal.</summary>
/// <remarks>Uses the established current-user no-UI protection primitive. Recovery inputs are never logged,
/// used to reopen source files or passed to content dispatch. Old records without a capture remain gated.
/// Metadata above the bound refuses before preparation; no plaintext companion store exists.</remarks>
public sealed class ProtectedNativeCompletionCapture : INativeDocumentSaveCompletionCapture
{
    private const int MaximumPlaintext = 128 * 1024;
    private static readonly JsonSerializerOptions Json = Options();
    /// <inheritdoc />
    public string Protect(DocumentSaveRequest request)
    {
        request.Validate(); if (request.DestinationOrigin is SimulatorDocumentContext || request.Source.CapturedEditingBaseline()?.Origin is SimulatorDocumentContext)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var capture = request with { PostSave = null, AcquisitionRecoveryEnvelope = null };
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(capture, Json);
        try
        {
            if (plain.Length > MaximumPlaintext) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            using var compressed = new MemoryStream();
            using (var encode = new BrotliStream(compressed, CompressionLevel.SmallestSize, true)) encode.Write(plain);
            var bytes = compressed.ToArray();
            try
            {
                var protectedBytes = ProtectedAcquisitionCapture.Transform(bytes, true);
                try { string value = Convert.ToBase64String(protectedBytes); if (value.Length > 4096) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable); return value; }
                finally { CryptographicOperations.ZeroMemory(protectedBytes); }
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    /// <inheritdoc />
    public DocumentSaveRequest Recover(DocumentSaveJournalEntry entry)
    {
        DocumentSaveJournalRules.Validate(entry);
        if (entry.CompletionRecoveryEnvelope is null) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var encrypted = Convert.FromBase64String(entry.CompletionRecoveryEnvelope); byte[] bytes = [];
        try
        {
            bytes = ProtectedAcquisitionCapture.Transform(encrypted, false);
            using var source = new MemoryStream(bytes, false); using var decode = new BrotliStream(source, CompressionMode.Decompress); using var plain = new MemoryStream(); var buffer = new byte[4096];
            try
            {
                for (int read; (read = decode.Read(buffer)) > 0;) { if (plain.Length + read > MaximumPlaintext) throw new InvalidDataException("Unbounded completion metadata"); plain.Write(buffer, 0, read); }
                var request = JsonSerializer.Deserialize<DocumentSaveRequest>(plain.GetBuffer().AsSpan(0, checked((int)plain.Length)), Json) ?? throw new InvalidDataException("Missing completion metadata");
                request.Validate();
                if (request.OperationId != entry.OperationId || request.ActorId != entry.ActorId || request.Intent.ArchiveId != entry.ArchiveId ||
                    request.Intent.Mode != entry.Mode || request.Intent.DocumentId != entry.TargetDocumentId || request.Intent.ImageId != entry.TargetImageId || request.Required != entry.Required)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
                return request;
            }
            finally { CryptographicOperations.ZeroMemory(buffer); CryptographicOperations.ZeroMemory(plain.GetBuffer()); }
        }
        finally { CryptographicOperations.ZeroMemory(encrypted); CryptographicOperations.ZeroMemory(bytes); }
    }
    internal static JsonSerializerOptions Options()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            Type[]? types = info.Type == typeof(DocumentReadContext)
                ? [typeof(WorkDocumentContext), typeof(CatalogDocumentContext), typeof(DocumentNodeContext), typeof(SharedDocumentContext), typeof(FaxAcquisitionContext), typeof(AdHocQueryDocumentContext), typeof(SavedQueryDocumentContext), typeof(SearchLinkedPreviewContext)]
                : info.Type == typeof(DocumentSaveSource)
                    ? [typeof(LocalDocumentSaveSource), typeof(EditingDocumentSaveSource), typeof(PreparedRemainderDocumentSaveSource), typeof(AcquiredFaxDocumentSaveSource), typeof(EditedAcquiredFaxDocumentSaveSource)] : null;
            if (types is null) return;
            info.PolymorphismOptions = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = "sourceKind", IgnoreUnrecognizedTypeDiscriminators = false };
            foreach (var type in types) info.PolymorphismOptions.DerivedTypes.Add(new(type, type.Name));
        });
        return new() { TypeInfoResolver = resolver, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true, MaxDepth = 32 };
    }
}
