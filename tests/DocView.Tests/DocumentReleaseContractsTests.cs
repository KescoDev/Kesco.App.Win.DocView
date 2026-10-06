using DocView.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Release contract and owner regressions without WPF, SQL or an output workflow.</summary>
public sealed class DocumentReleaseContractsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void MaskBitsAreIndependentObservations(int mask)
    {
        var observation = DocumentReleaseRightsObservation.FromMask(mask);
        Assert.Equal(mask, observation.RawMask);
        Assert.Equal((mask & 1) != 0, observation.CanEmail);
        Assert.Equal((mask & 2) != 0, observation.CanDownload);
        Assert.Equal((mask & 4) != 0, observation.CanPrint);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    [InlineData(int.MaxValue)]
    public void UnknownMaskBitsCannotCreateAnObservation(int mask) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentReleaseRightsObservation.FromMask(mask));

    [Fact]
    public void ProjectionRetainsSeparateCapturesAndRejectsInvalidBoundsWithoutTruncation()
    {
        const string raw = "  Причина Å🦊  "; const string projected = "  projected  ";
        var reason = DocumentReleaseProjectedReason.FromProjection(raw, projected);
        Assert.True(reason.RawValue == raw && reason.AuditValue == projected);
        Assert.Equal(300, DocumentReleaseProjectedReason.FromProjection(raw, new string('я', 300)).AuditValue.Length);
        foreach (var value in new[] { null, "", " ", " a ", "🦊" })
        {
            // One surrogate pair is two UTF16 units, matching SQL nvarchar bounds rather than grapheme counts.
            if (value == "🦊") Assert.NotNull(DocumentReleaseProjectedReason.FromProjection(value, "ok"));
            else Assert.Throws<ArgumentException>(() => DocumentReleaseProjectedReason.FromProjection(value!, "ok"));
        }
        foreach (var value in new[] { null, "", " ", new string('я', 301), string.Concat(Enumerable.Repeat("🦊", 151)) })
            Assert.Throws<ArgumentException>(() => DocumentReleaseProjectedReason.FromProjection(raw, value!));
    }

    [Fact]
    public void ResultStatesCannotFabricateSuccessOrAnIdentityOnFailure()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(null!));
        foreach (var issue in new[] { DocumentReleaseIssue.None, (DocumentReleaseIssue)999 })
        {
            Assert.Throws<ArgumentException>(() => DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(issue));
            Assert.Throws<ArgumentException>(() => DocumentReleaseAuditResult.Failed(issue));
            Assert.Throws<ArgumentException>(() => DocumentReleaseAuditResult.Unknown(issue));
        }
        foreach (var identity in new[] { 0, -1 })
            Assert.Throws<ArgumentOutOfRangeException>(() => DocumentReleaseAuditResult.Admitted(identity));
        foreach (var issue in Enum.GetValues<DocumentReleaseIssue>().Where(x => x != DocumentReleaseIssue.None))
        {
            var read = DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Failed(issue);
            Assert.False(read.Succeeded); Assert.Null(read.Value); Assert.Equal(issue, read.Issue);
            foreach (var audit in new[] { DocumentReleaseAuditResult.Failed(issue), DocumentReleaseAuditResult.Unknown(issue) })
            { Assert.Null(audit.AdmissionId); Assert.Equal(issue, audit.Issue); }
        }
        var admitted = DocumentReleaseAuditResult.Admitted(123);
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, admitted.Status);
        Assert.Equal(123, admitted.AdmissionId); Assert.Equal(DocumentReleaseIssue.None, admitted.Issue);
    }

    [Theory]
    [InlineData(DocumentReleaseIssue.ProtocolFailure)]
    [InlineData(DocumentReleaseIssue.TimedOut)]
    [InlineData(DocumentReleaseIssue.Unavailable)]
    [InlineData(DocumentReleaseIssue.AccessDenied)]
    [InlineData(DocumentReleaseIssue.ExecutionFailure)]
    [InlineData(DocumentReleaseIssue.Cancelled)]
    public async Task FailedReasonPreventsAuditWithoutRawFallback(DocumentReleaseIssue issue)
    {
        var ports = new Ports { Reason = (_, _) => Task.FromResult(DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Failed(issue)) };
        var result = await Owner(ports).AdmitArchiveAsync(11, 22, "synthetic-machine", "synthetic-directory", "  raw reason  ");
        Assert.Equal(DocumentReleaseAuditStatus.Failed, result.Status); Assert.Equal(issue, result.Issue);
        Assert.Equal(new[] { "Reason" }, ports.Order); Assert.Null(result.AdmissionId);
    }

    [Fact]
    public async Task SuccessfulAdmissionUsesProjectedReasonOnceAndDoesNotReplaceServerAuthorizationWithARead()
    {
        const string raw = "  synthetic raw  ";
        DocumentReleaseAuditRequest? captured = null;
        var ports = new Ports
        {
            Reason = (value, _) => Task.FromResult(DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Completed(
                DocumentReleaseProjectedReason.FromProjection(value, "projected"))),
            Audit = (request, _) => { captured = request; return Task.FromResult(DocumentReleaseAuditResult.Admitted(71)); }
        };
        var result = await Owner(ports).AdmitArchiveAsync(11, 22, "synthetic-machine", "synthetic-directory", raw);
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, result.Status); Assert.Equal(71, result.AdmissionId);
        Assert.Equal(new[] { "Reason", "Audit" }, ports.Order);
        Assert.NotNull(captured); Assert.True(captured.Reason.RawValue == raw && captured.Reason.AuditValue == "projected");
        Assert.True(captured.MachineName == "synthetic-machine" && captured.DestinationDirectory == "synthetic-directory");
        Assert.Equal(11, captured.DocumentId); Assert.Equal(22, captured.ImageId);
    }

    [Fact]
    public async Task InvalidHeadersAndReasonsNeverEnterDependencies()
    {
        var ports = new Ports(); var owner = Owner(ports);
        var requests = new[]
        {
            (0, 22, "machine", "directory", "reason"), (11, -1, "machine", "directory", "reason"),
            (11, 22, " ", "directory", "reason"), (11, 22, new string('m', 51), "directory", "reason"),
            (11, 22, "machine", " ", "reason"), (11, 22, "machine", new string('p', 501), "reason"),
            (11, 22, "machine", "directory", " a "), (11, 22, "machine", "directory", (string)null!)
        };
        foreach (var (doc, image, machine, directory, reason) in requests)
        {
            var result = await owner.AdmitArchiveAsync(doc, image, machine, directory, reason);
            Assert.Equal(DocumentReleaseIssue.InvalidInput, result.Issue); Assert.Equal(DocumentReleaseAuditStatus.Failed, result.Status);
        }
        Assert.Equal(DocumentReleaseIssue.InvalidInput, (await owner.ReadRightsAsync(0)).Issue);
        Assert.Equal(DocumentReleaseIssue.InvalidInput, (await owner.ProjectReasonAsync(" a ")).Issue);
        Assert.Empty(ports.Order);
    }

    [Fact]
    public async Task BrokenPortRowsOrRetargetedCaptureAreProtocolFailuresNeverAuditInput()
    {
        foreach (bool retarget in new[] { false, true })
        {
            var ports = new Ports
            {
                Reason = (_, _) => Task.FromResult(retarget
                    ? DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Completed(DocumentReleaseProjectedReason.FromProjection("different", "projected"))
                    : null!)
            };
            var owner = Owner(ports);
            Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await owner.ProjectReasonAsync("captured")).Issue);
            var audit = await owner.AdmitArchiveAsync(11, 22, "machine", "directory", "captured");
            Assert.Equal(DocumentReleaseIssue.ProtocolFailure, audit.Issue); Assert.Equal(DocumentReleaseAuditStatus.Failed, audit.Status);
            Assert.DoesNotContain("Audit", ports.Order);
        }
        var broken = new Ports { Rights = (_, _) => Task.FromResult<DocumentReleaseReadResult<DocumentReleaseRightsObservation>>(null!) };
        Assert.Equal(DocumentReleaseIssue.ProtocolFailure, (await Owner(broken).ReadRightsAsync(null)).Issue);
        broken.Audit = (_, _) => Task.FromResult<DocumentReleaseAuditResult>(null!);
        var unknown = await Owner(broken).AdmitArchiveAsync(11, 22, "machine", "directory", "captured");
        Assert.Equal(DocumentReleaseIssue.ProtocolFailure, unknown.Issue); Assert.Equal(DocumentReleaseAuditStatus.Unknown, unknown.Status);
    }

    [Fact]
    public async Task EveryRightsCallObservesItsOwnSourceAndValue()
    {
        var inputs = new List<int?>(); int mask = 1;
        var ports = new Ports { Rights = (id, _) => { inputs.Add(id); return Task.FromResult(
            DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(mask++))); } };
        var owner = Owner(ports);
        Assert.Equal(1, (await owner.ReadRightsAsync(null)).Value!.RawMask);
        Assert.Equal(2, (await owner.ReadRightsAsync(11)).Value!.RawMask);
        Assert.Equal(3, (await owner.ReadRightsAsync(11)).Value!.RawMask);
        Assert.Equal(new int?[] { null, 11, 11 }, inputs);
    }

    [Fact]
    public async Task CancellationBeforeDispatchPreservesCallerTokenAndStopsAudit()
    {
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        var ports = new Ports(); var owner = Owner(ports);
        var reads = new Func<Task>[] { () => owner.ReadRightsAsync(11, cancel.Token), () => owner.ProjectReasonAsync("reason", cancel.Token),
            () => owner.AdmitArchiveAsync(11, 22, "machine", "directory", "reason", cancel.Token) };
        foreach (var read in reads)
            Assert.Equal(cancel.Token, (await Assert.ThrowsAnyAsync<OperationCanceledException>(read)).CancellationToken);
        Assert.Empty(ports.Order);

        using var between = new CancellationTokenSource();
        ports.Reason = (raw, _) => { between.Cancel(); return Task.FromResult(Projected(raw)); };
        Assert.Equal(between.Token, (await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            owner.AdmitArchiveAsync(11, 22, "machine", "directory", "reason", between.Token))).CancellationToken);
        Assert.Equal(new[] { "Reason" }, ports.Order);
    }

    [Fact]
    public async Task DeadlineCancelsAndJoinsReadAndProjectionWithoutStartingAudit()
    {
        int completed = 0;
        var ports = new Ports
        {
            Rights = async (_, ct) => { try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return null!; } finally { completed++; } },
            Reason = async (_, ct) => { try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return null!; } finally { completed++; } }
        };
        var owner = Owner(ports, timeout: TimeSpan.FromMilliseconds(50));
        Assert.Equal(DocumentReleaseIssue.TimedOut, (await owner.ReadRightsAsync(11)).Issue);
        Assert.Equal(DocumentReleaseIssue.TimedOut, (await owner.ProjectReasonAsync("reason")).Issue);
        var result = await owner.AdmitArchiveAsync(11, 22, "machine", "directory", "reason");
        Assert.Equal(DocumentReleaseIssue.TimedOut, result.Issue); Assert.Equal(DocumentReleaseAuditStatus.Failed, result.Status);
        Assert.Equal(3, completed); Assert.DoesNotContain("Audit", ports.Order);
    }

    [Fact]
    public async Task DeadlineAfterWriterEntryIsUnknownAndJoinedWithoutReplay()
    {
        bool exited = false;
        var ports = new Ports { Audit = async (_, ct) => { try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return null!; } finally { exited = true; } } };
        var result = await Owner(ports, timeout: TimeSpan.FromMilliseconds(50)).AdmitArchiveAsync(11, 22, "machine", "directory", "reason");
        Assert.True(exited); Assert.Equal(DocumentReleaseAuditStatus.Unknown, result.Status);
        Assert.Equal(DocumentReleaseIssue.TimedOut, result.Issue); Assert.Null(result.AdmissionId);
        Assert.Equal(new[] { "Reason", "Audit" }, ports.Order);
    }

    [Fact]
    public async Task ExpiredDeadlineDoesNotAbandonDependencyCleanup()
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseCleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ports = new Ports
        {
            Rights = async (_, ct) =>
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return null!; }
                finally { cancelled.TrySetResult(); await releaseCleanup.Task; }
            }
        };
        var read = Owner(ports, timeout: TimeSpan.FromMilliseconds(50)).ReadRightsAsync(11);
        try
        {
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(read.IsCompleted);
        }
        finally { releaseCleanup.TrySetResult(); }
        Assert.Equal(DocumentReleaseIssue.TimedOut, (await read).Issue);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriterDeadlineKeepsEffectCertaintyAndTranslatesItsCancellation(bool unknown)
    {
        var ports = new Ports
        {
            Audit = async (_, ct) =>
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
                catch (OperationCanceledException) { }
                return unknown ? DocumentReleaseAuditResult.Unknown(DocumentReleaseIssue.Cancelled)
                    : DocumentReleaseAuditResult.Failed(DocumentReleaseIssue.Cancelled);
            }
        };
        var result = await Owner(ports, timeout: TimeSpan.FromMilliseconds(50)).AdmitArchiveAsync(11, 22, "machine", "directory", "reason");
        Assert.Equal(unknown ? DocumentReleaseAuditStatus.Unknown : DocumentReleaseAuditStatus.Failed, result.Status);
        Assert.Equal(DocumentReleaseIssue.TimedOut, result.Issue); Assert.Null(result.AdmissionId);
        Assert.Equal(new[] { "Reason", "Audit" }, ports.Order);
    }

    [Fact]
    public async Task AcknowledgementAfterOwnDeadlineStillPreservesActualIdentity()
    {
        var ports = new Ports
        {
            Audit = async (_, ct) =>
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
                catch (OperationCanceledException) { }
                return DocumentReleaseAuditResult.Admitted(71);
            }
        };
        var result = await Owner(ports, timeout: TimeSpan.FromMilliseconds(50)).AdmitArchiveAsync(11, 22, "machine", "directory", "reason");
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, result.Status); Assert.Equal(DocumentReleaseIssue.None, result.Issue);
        Assert.Equal(71, result.AdmissionId); Assert.Equal(new[] { "Reason", "Audit" }, ports.Order);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CallerCancellationAfterWriterEntryRetainsAcknowledgementOrUncertainty(bool acknowledged)
    {
        using var cancel = new CancellationTokenSource();
        var ports = new Ports
        {
            Audit = (_, ct) => { cancel.Cancel(); return acknowledged ? Task.FromResult(DocumentReleaseAuditResult.Admitted(71))
                : Task.FromException<DocumentReleaseAuditResult>(new OperationCanceledException(ct)); }
        };
        var result = await Owner(ports).AdmitArchiveAsync(11, 22, "machine", "directory", "reason", cancel.Token);
        Assert.Equal(acknowledged ? DocumentReleaseAuditStatus.Admitted : DocumentReleaseAuditStatus.Unknown, result.Status);
        Assert.Equal(acknowledged ? DocumentReleaseIssue.None : DocumentReleaseIssue.Cancelled, result.Issue);
        Assert.Equal(acknowledged ? 71 : (int?)null, result.AdmissionId);
        Assert.Equal(new[] { "Reason", "Audit" }, ports.Order);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExceptionsAreSafelyClassifiedAccordingToPossibleWriteEntry(bool inWriter)
    {
        var ports = new Ports();
        if (inWriter) ports.Audit = (_, _) => throw new InvalidOperationException("synthetic-sensitive-driver-message");
        else ports.Reason = (_, _) => throw new InvalidOperationException("synthetic-sensitive-driver-message");
        var result = await Owner(ports).AdmitArchiveAsync(11, 22, "machine", "directory", "reason");
        Assert.Equal(inWriter ? DocumentReleaseAuditStatus.Unknown : DocumentReleaseAuditStatus.Failed, result.Status);
        Assert.Equal(DocumentReleaseIssue.ExecutionFailure, result.Issue); Assert.Null(result.AdmissionId);
        Assert.Equal(inWriter ? new[] { "Reason", "Audit" } : new[] { "Reason" }, ports.Order);
    }

    [Fact]
    public async Task CompletionLoggingAndIncidentalStringsNeverExposeCapturesOrDriverMessages()
    {
        var logger = new SafeLogger(); var ports = new Ports();
        const string raw = "private-reason-sentinel"; const string machine = "private-machine-sentinel"; const string path = "private-directory-sentinel";
        var owner = Owner(ports, logger);
        var result = await owner.AdmitArchiveAsync(987654, 876543, machine, path, raw);
        ports.Rights = (_, _) => throw new InvalidOperationException("private-driver-sentinel");
        Assert.Equal(DocumentReleaseIssue.ExecutionFailure, (await owner.ReadRightsAsync(987654)).Issue);
        string messages = string.Join('\n', logger.Entries.Select(x => x.Text));
        foreach (var sensitive in new[] { raw, machine, path, "987654", "876543", "private-driver-sentinel" })
            Assert.DoesNotContain(sensitive, messages, StringComparison.Ordinal);
        Assert.All(logger.Entries, entry => Assert.Null(entry.Exception));
        Assert.Contains(logger.Entries, x => x.Level == LogLevel.Warning);
        Assert.Contains(logger.Entries, x => x.Level == LogLevel.Information);
        Assert.Equal(4, logger.Entries.Count);
        Assert.All(logger.Entries, x => { Assert.Contains("elapsed", x.Text); Assert.Contains("thread", x.Text); });
        Assert.Contains(logger.Entries, x => x.State.Any(p => p.Key == "OperationId" && p.Value is Guid));
        Assert.Contains(logger.Entries, x => x.State.Any(p => p.Key == "Outcome" && Equals(p.Value, "Admitted")));
        var reason = DocumentReleaseProjectedReason.FromProjection(raw, "private-projection-sentinel");
        Assert.Equal(nameof(DocumentReleaseProjectedReason), reason.ToString());
        Assert.Equal(nameof(DocumentReleaseAuditRequest), new DocumentReleaseAuditRequest(987654, 876543, machine, path, reason).ToString());
        Assert.Equal(nameof(DocumentReleaseAuditResult), result.ToString());
        Assert.Equal(nameof(DocumentReleaseRightsObservation), DocumentReleaseRightsObservation.FromMask(7).ToString());
        Assert.Equal("DocumentReleaseReadResult", Projected(raw).ToString());
    }

    [Fact]
    public async Task BrokenLoggingCannotReplaceAcknowledgementOrCancellation()
    {
        var owner = Owner(new Ports(), new SafeLogger { Throw = true });
        Assert.Equal(DocumentReleaseAuditStatus.Admitted, (await owner.AdmitArchiveAsync(11, 22, "machine", "directory", "reason")).Status);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Equal(cancelled.Token, (await Assert.ThrowsAnyAsync<OperationCanceledException>(() => owner.ReadRightsAsync(11, cancelled.Token))).CancellationToken);
    }

    [Fact]
    public void ReleaseContractsHaveNoPresentationDatabaseImagingOrOutputTypesInPublicSurface()
    {
        var types = new[] { typeof(IDocumentReleaseRightsReader), typeof(IDocumentReleaseReasonProjector), typeof(IArchiveDownloadAuditWriter),
            typeof(DocumentReleaseAdmission), typeof(DocumentReleaseAuditRequest), typeof(DocumentReleaseProjectedReason),
            typeof(DocumentReleaseRightsObservation), typeof(DocumentReleaseAuditResult), typeof(DocumentReleaseReadResult<>) };
        foreach (var type in types)
        {
            var signatures = type.GetMethods().SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Append(m.ReturnType))
                .Concat(type.GetProperties().Select(p => p.PropertyType)).Concat(type.GetConstructors().SelectMany(c => c.GetParameters().Select(p => p.ParameterType)));
            foreach (var signature in signatures)
            foreach (var dependency in Flatten(signature))
            {
                string ns = dependency.Namespace ?? "";
                Assert.False(ns.StartsWith("System.Windows", StringComparison.Ordinal));
                Assert.False(ns.StartsWith("Avalonia", StringComparison.Ordinal));
                Assert.False(ns.StartsWith("DocView.DataAccess", StringComparison.Ordinal));
                Assert.False(ns.StartsWith("DocView.Imaging", StringComparison.Ordinal));
                Assert.DoesNotContain("Output", dependency.Name, StringComparison.Ordinal);
            }
        }
    }

    private static IEnumerable<Type> Flatten(Type type) => new[] { type }.Concat(type.IsGenericType ? type.GetGenericArguments().SelectMany(Flatten) : []);
    private static DocumentReleaseAdmission Owner(Ports ports, ILogger<DocumentReleaseAdmission>? logger = null, TimeSpan? timeout = null) =>
        new(ports, ports, ports, logger ?? NullLogger<DocumentReleaseAdmission>.Instance, timeout);
    private static DocumentReleaseReadResult<DocumentReleaseProjectedReason> Projected(string raw) =>
        DocumentReleaseReadResult<DocumentReleaseProjectedReason>.Completed(DocumentReleaseProjectedReason.FromProjection(raw, "projected"));

    // Private substitutes deliberately carry no production database/output dependency and record ordering only.
    private sealed class Ports : IDocumentReleaseRightsReader, IDocumentReleaseReasonProjector, IArchiveDownloadAuditWriter
    {
        internal List<string> Order { get; } = [];
        internal Func<int?, CancellationToken, Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>>> Rights { get; set; } =
            (_, _) => Task.FromResult(DocumentReleaseReadResult<DocumentReleaseRightsObservation>.Completed(DocumentReleaseRightsObservation.FromMask(4)));
        internal Func<string, CancellationToken, Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>>> Reason { get; set; } =
            (raw, _) => Task.FromResult(Projected(raw));
        internal Func<DocumentReleaseAuditRequest, CancellationToken, Task<DocumentReleaseAuditResult>> Audit { get; set; } =
            (_, _) => Task.FromResult(DocumentReleaseAuditResult.Admitted(71));
        public Task<DocumentReleaseReadResult<DocumentReleaseRightsObservation>> ReadAsync(int? id, CancellationToken token)
        { Order.Add("Rights"); return Rights(id, token); }
        public Task<DocumentReleaseReadResult<DocumentReleaseProjectedReason>> ProjectAsync(string raw, CancellationToken token)
        { Order.Add("Reason"); return Reason(raw, token); }
        public Task<DocumentReleaseAuditResult> WriteAsync(DocumentReleaseAuditRequest request, CancellationToken token)
        { Order.Add("Audit"); return Audit(request, token); }
    }

    private sealed class SafeLogger : ILogger<DocumentReleaseAdmission>
    {
        internal bool Throw { get; init; }
        internal List<(LogLevel Level, string Text, Exception? Exception, KeyValuePair<string, object?>[] State)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (Throw) throw new InvalidOperationException("synthetic logging failure");
            Entries.Add((level, formatter(state, exception), exception, ((IEnumerable<KeyValuePair<string, object?>>)state!).ToArray()));
        }
    }
}
