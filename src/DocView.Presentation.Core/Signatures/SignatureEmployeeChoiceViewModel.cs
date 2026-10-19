using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Намерение одной исходной кнопки подписанта; удаление доступно только для прошедшего проверку действующего лица.</summary>
public sealed record SignatureEmployeeChoice(int EmployeeId, bool RemoveFromWork = false);

/// <summary>Независимое от среды состояние исходного SelectSignEmployeeDialog с фиксированными сотрудниками и параметрами и наблюдаемым сохранением исходной настройки.</summary>
/// <remarks>Created after a current signature review, using the independently read user default. Selecting a final/annul
/// button persists the message preference before returning an intent; no SQL signature is performed here. Parent owns
/// the returned choice and awaits disposal. Cancel/close cannot be mistaken for selection. No UI/provider types or timers.</remarks>
public sealed class SignatureEmployeeChoiceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private bool stopping, sendMessage;
    private Task? disposal;
    /// <summary>Зафиксированные сведения о подписи и сотрудниках для создания кнопок; подписи кнопок не журналируются.</summary>
    public DocumentSignatureSnapshot Snapshot { get; }
    /// <summary>Деловая операция первичной, окончательной подписи или аннулирования; геометрия штампа относится к другому процессу.</summary>
    public DocumentSignatureKind Kind { get; }
    /// <summary>Явный флажок; ввод заморожен во время сохранения одного выбора.</summary>
    public bool SendMessage { get => sendMessage; set { if (!stopping && !ChooseCommand.IsRunning) { sendMessage = value; Changed(); } } }
    /// <summary>Только принятая кнопка создаёт неизменяемое намерение подписанта; null означает отмену или незавершённость.</summary>
    public DocumentSignatureIntent? Result { get; private set; }
    /// <summary>Безопасная ошибка настройки; неудачный выбор не сообщает о созданной подписи.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Проверяет выбор сотрудника и удаления, сохраняет исходную настройку оператора, когда применимо.</summary>
    public AsyncUiCommand ChooseCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Фиксирует проверенную область и только что прочитанное вызывающим значение сообщения по умолчанию без запуска ввода-вывода.</summary>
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
    /// <summary>Отменяет выбор настройки и ожидает его завершения до закрытия собственного диалога родителем.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; await ChooseCommand.DisposeAsync(); PropertyChanged = null; }
}
