using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class AbortJournalCompatibilityTests
{
    [Theory]
    [InlineData(DocumentSaveIssue.Denied)]
    [InlineData(DocumentSaveIssue.Cancelled)]
    [InlineData(DocumentSaveIssue.Conflict)]
    [InlineData(DocumentSaveIssue.DependencyFailed)]
    public void Production_strict_reader_retains_known_abort_code(DocumentSaveIssue issue)
    {
        var entry = Accepted() with { Revision = 1, Phase = DocumentSavePhase.Aborted, AbortIssue = issue };
        Assert.Equal(issue, Parse(Serialize(entry)).AbortIssue);
        Assert.Null(Parse(Serialize(entry with { AbortIssue = null })).AbortIssue);
    }

    [Fact]
    public void Abort_reason_is_not_accepted_on_unfinished_or_successful_records_and_cannot_change_during_cleanup()
    {
        var entry = Accepted();
        Assert.Throws<InvalidDataException>(() => DocumentSaveJournalRules.Validate(entry with { AbortIssue = DocumentSaveIssue.Denied }));
        var aborted = entry with { Revision = 1, Phase = DocumentSavePhase.Aborted, AbortIssue = DocumentSaveIssue.Denied };
        var cleaned = aborted with { Revision = 2, CleanupPending = false };
        DocumentSaveJournalRules.ValidateTransition(aborted, cleaned);
        Assert.Throws<InvalidDataException>(() => DocumentSaveJournalRules.ValidateTransition(aborted, cleaned with { AbortIssue = DocumentSaveIssue.Conflict }));
        Assert.Throws<InvalidDataException>(() => DocumentSaveJournalRules.Validate(aborted with { AbortIssue = (DocumentSaveIssue)999 }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actual_owned_worker_roundtrips_historical_and_new_abort_records(bool historical)
    {
        string temp = Path.GetFullPath(Path.GetTempPath());
        string root = Path.GetFullPath(Path.Combine(temp, "docview-save-journal-" + Guid.NewGuid().ToString("N")));
        if (!root.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Owned root escaped temp");
        var journal = new ProcessDocumentSaveJournal(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            NullLogger<ProcessDocumentSaveJournal>.Instance, root);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            var accepted = Accepted(); await journal.WriteAsync(accepted, null, limit.Token);
            var aborted = accepted with { Revision = 1, Phase = DocumentSavePhase.Aborted, AbortIssue = historical ? null : DocumentSaveIssue.Denied };
            await journal.WriteAsync(aborted, 0, limit.Token);
            var restored = await journal.ReadAsync(aborted.OperationId, limit.Token);
            Assert.Equal(aborted, restored);
            Assert.Equal(historical ? null : DocumentSaveIssue.Denied, restored!.AbortIssue);
            await journal.WriteAsync(restored with { Revision = 2, CleanupPending = false }, 1, limit.Token);
            Assert.Empty(await journal.ReadPendingAsync(8, limit.Token));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static DocumentSaveJournalEntry Accepted() => new(Guid.NewGuid(), 0, 1, DocumentSaveMode.NewDocument, 1, null, null,
        DocumentSavePhase.Accepted, null, null, null, DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.None)
    { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, true), CleanupPending = true };
    private static string Serialize(DocumentSaveJournalEntry entry) => JsonSerializer.Serialize(entry,
        new JsonSerializerOptions { Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } });
    private static DocumentSaveJournalEntry Parse(string json) => (DocumentSaveJournalEntry)typeof(ProcessDocumentSaveJournal)
        .GetMethod("Parse", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [json, null])!;
}
