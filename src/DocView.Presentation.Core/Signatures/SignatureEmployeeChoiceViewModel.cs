using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>One source signer button intent; removal is available only for the authenticated actor.</summary>
public sealed record SignatureEmployeeChoice(int EmployeeId, bool RemoveFromWork = false);

/// <summary>Portable source SelectSignEmployeeDialog state with frozen employees/options and observed source preference persistence.</summary>
/// <remarks>Created after a current signature review, using the independently read user default. Selecting a final/annul
/// button persists the message preference before returning an intent; no SQL signature is performed here. Parent owns
/// the returned choice and awaits disposal. Cancel/close cannot be mistaken for selection. No UI/provider types or timers.</remarks>
public sealed class SignatureEmployeeChoiceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private bool stopping, sendMessage;
    private Task? disposal;
    /// <summary>Captured signature/employee facts for button construction; captions are never logged.</summary>
    public DocumentSignatureSnapshot Snapshot { get; }
    /// <summary>Primary/final/annul business operation; stamp geometry belongs to a different workflow.</summary>
    public DocumentSignatureKind Kind { get; }
    /// <summary>Explicit checkbox; input is frozen while one choice is persisted.</summary>
    public bool SendMessage { get => sendMessage; set { if (!stopping && !ChooseCommand.IsRunning) { sendMessage = value; Changed(); } } }
    /// <summary>Only an accepted button produces the immutable signer intent; null means cancel/incomplete.</summary>
    public DocumentSignatureIntent? Result { get; private set; }
    /// <summary>Safe preference error; a failed choice never claims a created signature.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Validates employee/removal choices and persists the source operator preference where applicable.</summary>
    public AsyncUiCommand ChooseCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Captures a reviewed scope and the caller's freshly read message default without starting I/O.</summary>
    public SignatureEmployeeChoiceViewModel(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, bool messageDefault,
        SignaturePreferencesService preferences, ILogger<SignatureEmployeeChoiceViewModel> logger)
    {
        if (kind is not (DocumentSignatureKind.Primary or DocumentSignatureKind.Final or DocumentSignatureKind.Annul) || !snapshot.CanAdd(kind))
            throw new ArgumentException("Unavailable signer choice.");
        Snapshot = snapshot; Kind = kind; sendMessage = messageDefault;
        ChooseCommand = new(async (value, token) =>
        {
            var choice = (SignatureEmployeeChoice)value!; var intent = new DocumentSignatureIntent(Kind, choice.EmployeeId, SendMessage, choice.RemoveFromWork);
            Result = null; Status = "";
            try
            {
                if (Kind != DocumentSignatureKind.Primary) await preferences.WriteAsync(intent.SendMessage, token);
                token.ThrowIfCancellationRequested(); Result = intent;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { if (error is not ISqlDiagnosticFailure { SqlDiagnosticPublished: true }) logger.LogWarning("Signer preference choice failed: {ExceptionType}", error.GetType().Name); Status = "Не удалось сохранить настройку. Подпись не создана."; }
            finally { Changed(); }
        }, logger, value => !stopping && Result is null && value is SignatureEmployeeChoice choice &&
            Snapshot.Employees.Any(x => x.Id == choice.EmployeeId) && (!choice.RemoveFromWork || choice.EmployeeId == Snapshot.Properties.ActorId));
    }
    private void Changed() { if (!stopping) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Cancels/joins preference choice before parent closes the owned chooser.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; await ChooseCommand.DisposeAsync(); PropertyChanged = null; }
}
