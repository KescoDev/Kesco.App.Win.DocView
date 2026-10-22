using System.Windows;

namespace DocView.Presentation.Wpf;

/// <summary>Configured source/transport factories for the main shell; absent native capabilities remain disabled.</summary>
/// <remarks>Factories construct an owned modeless view from captured authority, without starting a send/save.
/// They must not substitute simulator IDs for the shell's native current document. MainWindow retains and
/// observes actual closure before releasing its dependencies.</remarks>
internal sealed record FeatureEntryPoints(Func<Window, Window>? Mail = null, Func<Window, Window>? Print = null,
    Func<Window, Window>? Incoming = null, Func<Window, Window>? Fax = null, Func<Window, Window>? MailHistory = null,
    Func<Window, Window>? Scanner = null,
    Func<Window, DocView.Domain.DocumentReadContext, int, CancellationToken, Task<Window>>? IncomingAdd = null,
    Func<Window, DocView.Domain.DocumentReadContext, DocView.Domain.DocumentImageMetadata, CancellationToken, Task<Window>>? NativePrint = null,
    Func<Window, DocView.Domain.DocumentReadContext, DocView.Domain.DocumentImageMetadata, DocView.Domain.MailResponseContext?, CancellationToken, Task<Window>>? NativeMail = null,
    Func<Window, DocView.Domain.DocumentReadContext, DocView.Domain.DocumentImageMetadata, CancellationToken, Task<Window>>? NativeMailHistory = null,
    Func<Window, DocView.Domain.DocumentReadContext, int[], DocView.Domain.DocumentImageMetadata?, CancellationToken, Task<Window>>? NativeMailSelection = null,
    Func<Window, DocView.Domain.FaxDirection, CancellationToken, Task<Window>>? NativeFax = null,
    bool NativeFaxIncoming = false, bool NativeFaxOutgoing = false,
    Func<Window, DocView.Application.LegacyWorkspaceContext, string?, CancellationToken, Task<Window>>? ExternalFolders = null,
    Func<Window, string, CancellationToken, Task<Window>>? NativeIncomingFile = null,
    Func<Window, DocView.Domain.DocumentReadContext, int, CancellationToken, Task<Window>>? NativeElectronicFormPrint = null,
    Func<Window, DocView.Domain.DocumentReadContext, DocView.Domain.DocumentImageMetadata, CancellationToken, Task<Window>>? NativeImageDelete = null,
    Func<Window, DocView.Presentation.Core.DocumentArchiveReviewKind, DocView.Domain.DocumentReadContext, int, int?, CancellationToken, Task<Window>>? NativeArchiveMutation = null,
    Func<Window, Guid, CancellationToken, Task<Window>>? NativeImageDeleteRecovery = null,
    Func<Window, Guid, CancellationToken, Task<Window>>? NativeArchiveMutationRecovery = null,
    Func<Window, DocView.Domain.DocumentReadContext, int, DocView.Presentation.Core.DocumentEditorViewModel, CancellationToken, Task>? NativeCopy = null,
    Func<Window, DocView.Domain.DocumentReadContext, int, DocView.Presentation.Core.DocumentEditorViewModel, bool, CancellationToken, Task>? NativeCopySelection = null,
    Func<DocView.Presentation.Core.DocumentEditorViewModel?>? NativeCopySource = null,
    Func<Window, DocView.Domain.DocumentReadContext, int, CancellationToken, Task<Window>>? ScannerAdd = null,
    Func<Window, CancellationToken, Task<Window>>? NativeHelp = null,
    Func<CancellationToken, Task<string>>? ResolveScannerFolder = null,
    Func<CancellationToken, Task<IReadOnlyList<string>>>? ResolveScannerFolders = null,
    Func<Window, DocView.Application.EditingOutputCopyCapture, string, DocView.Domain.OutputLocalProvenance, CancellationToken, Task<Window>>? NativeLocalMail = null);
