using System.Collections.Immutable;
using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Подключение существующей цели приложения к тому же механизму отдельного сохранения и реестру затронутых редакторов.</summary>
internal sealed partial class DocumentSaveStandDesktop
{
    private DocumentRenditionSaveWindow? renditionWindow;
    private DocumentContentSnapshot? committedContent;
    private readonly bool renditionResponseLoss = ReadRenditionResponseLoss();
    private Guid? renditionOperation;
    /// <summary>Замкнутый выбор ошибки только отдельного стенда; реальное подключение и обычные значения по умолчанию его не устанавливают.</summary>
    private static bool ReadRenditionResponseLoss() => Environment.GetEnvironmentVariable("DOCVIEW_SAVE_RENDITION_RESPONSE_LOSS") switch
    {
        null or "" or "None" => false,
        "Once" => true,
        _ => throw new ArgumentException("Invalid standalone rendition fault selector.")
    };
    /// <inheritdoc />
    public DocumentContentSnapshot? CommittedContent => committedContent;

    /// <summary>Перезагружает метаданные только по фактическому полному ответу без контрольной точки и повторного открытия источника.</summary>
    private async Task RefreshCommittedContentAsync(DocumentSaveResult actual, CancellationToken token)
    {
        if (!actual.IsComplete || actual.Backend != DocumentSaveBackend.SimulatorArchive || actual.Identities is null)
            throw new InvalidOperationException("A complete standalone receipt is required.");
        // Уже завершённая публикация остаётся наблюдаемой, даже если закрытие диалога отменило его ввод.
        // Этот отдельно ограниченный запрос только для чтения всё равно ожидается корнем до завершения зависимостей.
        using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await RefreshChosenContentAsync(actual.Identities.DocumentId, observation.Token);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveResult?> SaveRenditionAsync(DocumentSaveResult original, bool printedForm, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested(); RequireWriteAdmission();
        if (!IsAvailable || renditionWindow is not null || !original.IsComplete ||
            original.Backend != DocumentSaveBackend.SimulatorArchive || original.Identities is null)
            throw new InvalidOperationException("Complete standalone target receipt is required.");
        var current = runtime!;
        var confirmed = await current.Saves.RecoverAsync(original.OperationId, token);
        if (!confirmed.IsComplete || confirmed.Identities != original.Identities || confirmed.Required != original.Required || confirmed.Backend != original.Backend)
            throw new DocumentContentException("Сохранение выбранного документа больше не подтверждено.");
        var target = await current.ImageDeletion.ReadAsync(current.Context, original.Identities.DocumentId, token) ??
            throw new DocumentContentException("Выбранный документ недоступен.");
        return await ShowRenditionAsync(target, printedForm, token);
    }

    /// <inheritdoc />
    public async Task<DocumentSaveResult?> SaveSelectedRenditionAsync(bool printedForm, CancellationToken token)
    {
        owner.Dispatcher.VerifyAccess(); token.ThrowIfCancellationRequested(); RequireWriteAdmission();
        var target = await CurrentTargetAsync(token);
        return await ShowRenditionAsync(target.Facts, printedForm, token);
    }

    /// <summary>Разделяет существующую проверку локального импорта между проверенными целями квитанций и свежими целями каталога.</summary>
    private async Task<DocumentSaveResult?> ShowRenditionAsync(DocumentMergeFacts target, bool printedForm, CancellationToken token)
    {
        if (!IsAvailable || renditionWindow is not null) throw new InvalidOperationException("Rendition review unavailable.");
        var current = runtime!;
        if (printedForm && target.Properties.Values.TypeId != 1)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var picker = new DocumentSaveInteraction(owner.Dispatcher, () => owner, current.Artifacts.RegisterImport);
        var picked = await picker.PickSourceAsync(token);
        if (picked is null) return null;
        DocumentRenditionSaveViewModel? model = null;
        DocumentRenditionSaveWindow? window = null;
        try
        {
            var properties = target.Properties;
            var input = new DocumentPropertyDraft(properties.Values, !string.IsNullOrEmpty(properties.Values.Name),
                string.IsNullOrEmpty(properties.Values.Number), properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId).ToImmutableArray());
            var request = new DocumentSaveRequest(Guid.NewGuid(), current.Context.ActorId, current.Context, properties,
                new LocalDocumentSaveSource(picked.Registration.Selection),
                new(printedForm ? DocumentSaveMode.PrintedForm : DocumentSaveMode.NewImage, 1, properties.DocumentId, null,
                    printedForm ? 7 : null, target.MainImageId is null, null, input),
                new(picked.SuggestedFormat, [], []), [], null, []);
            var warningInteraction = new DocumentSaveInteraction(owner.Dispatcher, () => window ?? owner, current.Artifacts.RegisterImport);
            var interaction = new RenditionInteraction(this, warningInteraction, target, () => window ?? owner);
            model = new(request, DocumentSaveBackend.SimulatorArchive, current.Boundary, current.Saves, interaction,
                logging.CreateLogger<DocumentRenditionSaveViewModel>(), picked.Registration);
            renditionOperation = request.OperationId;
            window = new(model, target, logging, Types, Persons) { Owner = owner }; renditionWindow = window;
            await OwnedWindowRequest.ObserveAsync(window, window.ShowAsync(), token);
            if (model.Result?.IsComplete == true) await RefreshCommittedContentAsync(model.Result, token);
            return model.Result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested && model?.Result is not null)
        { return model.Result; }
        finally
        {
            renditionOperation = null;
            // Ошибка закрытия не должна стирать фактическую публикацию, неизвестный ответ или точный дескриптор восстановления корневого владельца.
            if (model?.Result is { } actual) saveObservation = actual;
            if (window is not null) { await window.CloseOwnedAsync(); renditionWindow = null; }
            else if (model is not null) await model.DisposeAsync();
            else picked.Registration.Dispose();
        }
    }

    /// <summary>Ограниченное подтверждение точной цели и существующая проверка правок; резервированием группы владеет только отправка.</summary>
    private sealed class RenditionInteraction(DocumentSaveStandDesktop desktop, IDocumentSaveInteraction warnings,
        DocumentMergeFacts target, Func<Window> parent) : IDocumentRenditionSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> issues, CancellationToken token) => warnings.ConfirmAsync(issues, token);
        public async Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token)
        {
            var current = desktop.runtime ?? throw new ObjectDisposedException(nameof(DocumentSaveStandDesktop));
            var fresh = await current.ImageDeletion.ReadAsync(current.Context, target.Properties.DocumentId, token);
            if (fresh is null || !target.HasSameRevision(fresh)) return false;
            var removed = target.Images.Where(image => image.PrintedFormId == captured.Intent.PrintedFormId && captured.Intent.PrintedFormId is not null).ToArray();
            if (removed.Length != 0)
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
                using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
                var window = new DocumentRenditionConfirmationWindow(target, captured.Intent.MakeMain, removed) { Owner = parent() };
                try
                {
                    await OwnedWindowRequest.ObserveAsync(window, window.ReviewAsync(), request.Token);
                    if (!window.Accepted) return false;
                }
                finally { await window.CloseOwnedAsync(); }
                if (desktop.savedEditor is { } editor && removed.Any(image => image.ImageId == editor.ViewModel.ArchiveKey?.Image.ImageId))
                {
                    if (!editor.ViewModel.CanEdit || !await editor.ViewModel.PrepareLeaveAsync(EditingLeaveReason.Navigation, token)) return false;
                    await editor.CloseOwnedAsync();
                    if (ReferenceEquals(desktop.savedEditor, editor)) desktop.savedEditor = null;
                }
            }
            fresh = await current.ImageDeletion.ReadAsync(current.Context, target.Properties.DocumentId, token);
            return fresh is not null && target.HasSameRevision(fresh);
        }
    }
}
