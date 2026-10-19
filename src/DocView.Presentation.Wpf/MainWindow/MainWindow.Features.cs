using System.Windows;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly FeatureEntryPoints? featureEntries;
    /// <summary>Текущий подтверждённый реальный исполнитель нового владельца операции без искусственной подстановки.</summary>
    internal int NativeFeatureActor => !closing && shell.OwnEmployeeId is > 0 ? shell.OwnEmployeeId.Value :
        throw new InvalidOperationException("Authenticated actor unavailable.");
    private readonly Dictionary<string, (Window View, Task Closed)> featureWindows = [];
    private readonly Dictionary<string, Task> featureConstructions = [];
    private readonly Dictionary<string, CancellationTokenSource> featureAdmission = [];
    private async Task OpenExternalFoldersAsync(DocView.Application.LegacyWorkspaceContext kind, string? path = null)
    {
        if (closing) return;
        if (kind == DocView.Application.LegacyWorkspaceContext.Scaner && path is null && featureEntries?.ResolveScannerFolders is { } scanners)
        { await OpenScannersAsync(await scanners(startupLifetime.Token)); return; }
        if (kind == DocView.Application.LegacyWorkspaceContext.Scaner && featureEntries?.ResolveScannerFolder is { } scanner)
        {
            path ??= await scanner(startupLifetime.Token);
            await OpenScannerAsync(path); return;
        }
        if (kind == DocView.Application.LegacyWorkspaceContext.SystemFolder && path is null)
        {
            var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Папка документов", Multiselect = false };
            if (picker.ShowDialog(this) != true) return;
            path = picker.FolderName;
        }
        if (kind == DocView.Application.LegacyWorkspaceContext.SystemFolder && path is not null)
        { await OpenExternalDirectoryAsync(path, DocView.Domain.IncomingFolderKind.SystemFolder); return; }
        if (featureEntries?.ExternalFolders is not { } factory) return;
        string? captured = path;
        await OpenCapturedFeatureAsync("External" + kind + ":" + captured, token => factory(this, kind, captured, token));
    }
    private Task OpenIncomingFileAsync(string path) => OpenExternalFileAsync(path, startupLifetime.Token);
    private Task OpenNativeFaxAsync(DocView.Domain.FaxDirection direction) => featureEntries?.ExternalFolders is not null
        ? OpenExternalFoldersAsync(direction == DocView.Domain.FaxDirection.Incoming ? DocView.Application.LegacyWorkspaceContext.FaxIn : DocView.Application.LegacyWorkspaceContext.FaxOut)
        : featureEntries?.NativeFax is not { } factory ? OpenFeatureAsync("Fax", featureEntries?.Fax)
        : OpenCapturedFeatureAsync("Fax" + direction, token => factory(this, direction, token));
    private Task OpenIncomingAddAsync()
    {
        if (closing || featureEntries?.IncomingAdd is not { } factory ||
            workspace.ReadContext is not { } origin || workspace.Details is not { } document) return Task.CompletedTask;
        return OpenCapturedFeatureAsync("IncomingAdd", token => factory(this, origin, document.DocumentId, token));
    }
    private Task OpenNativePrintAsync()
    {
        if (model.Preview?.SelectedVariant?.Kind != DocView.Domain.ContentVariantKind.ElectronicData && featureEntries?.NativePrint is null)
            return OpenFeatureAsync("Print", featureEntries?.Print);
        if (closing || featureEntries is not { } features || model.Preview?.ContentContext is not { } origin || workspace.Details is not { } document)
            return Task.CompletedTask;
        var image = model.Preview.SelectedImage; var variant = model.Preview.SelectedVariant;
        string key = variant?.Kind == DocView.Domain.ContentVariantKind.ElectronicData ? "ElectronicFormPrint:" + document.DocumentId : "Print";
        return OpenCapturedFeatureAsync(key, token =>
            DocumentFeatureRoutes61.PrintAsync(features, this, origin, document.DocumentId, image, variant, token));
    }
    /// <summary>Фиксирует выбранное реальное изображение до любого ожидания; общая привязка меню передаётся владельцу.</summary>
    internal Task OpenNativeImageDeleteAsync()
    {
        if (closing || nativeSaveBusy || NativeCommandIsOpen || NativeImageDeleteFactory is not { } factory || model.Preview?.ContentContext is not { } origin || model.Preview.SelectedImage is not { } image)
            throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.CapabilityUnavailable);
        return OpenNativeCommandWindowAsync("ImageDelete:" + image.ImageId, [image.DocumentId],
            token => factory(this, origin, image, token));
    }
    /// <summary>Фиксирует точные выбранные реальные идентификаторы документов для дополнительного подключения общего меню.</summary>
    internal Task OpenNativeArchiveMutationAsync(DocView.Presentation.Core.DocumentArchiveReviewKind kind)
    {
        if (closing || nativeSaveBusy || NativeCommandIsOpen || NativeArchiveMutationFactory is not { } factory || workspace.ReadContext is not { } origin)
            throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.CapabilityUnavailable);
        int[] selected = documents.SelectedItems.Cast<DocView.Presentation.Core.ArchiveDocumentRow>().Select(row => row.DocumentId).Distinct().ToArray();
        if (selected.Length != (kind == DocView.Presentation.Core.DocumentArchiveReviewKind.Merge ? 2 : 1) ||
            kind != DocView.Presentation.Core.DocumentArchiveReviewKind.Merge && workspace.Details?.DocumentId != selected[0])
            throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.ReviewRequired);
        int first = selected[0];
        int? second = kind == DocView.Presentation.Core.DocumentArchiveReviewKind.Merge ? selected[1] : null;
        return OpenNativeCommandWindowAsync("ArchiveMutation:" + first, selected,
            token => factory(this, kind, origin, first, second, token));
    }
    /// <summary>Передача из меню и журнала восстановления использует точную удержанную операцию, а не текущий основной выбор.</summary>
    internal Task OpenNativeArchiveMutationRecoveryAsync(Guid operationId)
    {
        var factory = featureEntries?.NativeArchiveMutationRecovery ?? (nativeSave is null ? null :
            (Func<Window, Guid, CancellationToken, Task<Window>>)nativeSave.CreateArchiveMutationRecoveryWindowAsync);
        if (closing || nativeSaveBusy || NativeCommandIsOpen || factory is null || operationId == Guid.Empty)
            throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.CapabilityUnavailable);
        return OpenNativeCommandWindowAsync("NativeMutationRecovery:" + operationId.ToString("N"), [],
            token => factory(this, operationId, token));
    }
    /// <summary>Восстановление точного исторического удаления изображения, независимое от текущего основного выбора изображения и документа.</summary>
    internal Task OpenNativeImageDeleteRecoveryAsync(Guid operationId)
    {
        var factory = featureEntries?.NativeImageDeleteRecovery ?? (nativeSave is null ? null :
            (Func<Window, Guid, CancellationToken, Task<Window>>)nativeSave.CreateImageDeletionRecoveryWindowAsync);
        if (closing || nativeSaveBusy || NativeCommandIsOpen || factory is null || operationId == Guid.Empty)
            throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.CapabilityUnavailable);
        return OpenNativeCommandWindowAsync("NativeImageDeletionRecovery:" + operationId.ToString("N"), [],
            token => factory(this, operationId, token));
    }
    private Task OpenNativeMailAsync(bool history)
    {
        if (!history && featureEntries?.NativeMailSelection is not null)
        {
            if (closing || workspace.ReadContext is not { } context) return Task.CompletedTask;
            int[] ids = documents.SelectedItems.Cast<DocView.Presentation.Core.ArchiveDocumentRow>().Select(row => row.DocumentId).Distinct().ToArray();
            if (ids.Length is < 1 or > 16) return Task.CompletedTask;
            var selected = ids.Length == 1 && model.Preview?.SelectedImage is { } rendition && rendition.DocumentId == ids[0] ? rendition : null;
            return OpenCapturedFeatureAsync("Mail", token => DocumentFeatureRoutes61.MailAsync(featureEntries!, this, context, ids, selected, token));
        }
        string key = history ? "MailHistory" : "Mail";
        if (history ? featureEntries?.NativeMailHistory is null : featureEntries?.NativeMail is null)
            return OpenFeatureAsync(key, history ? featureEntries?.MailHistory : featureEntries?.Mail);
        if (closing || model.Preview?.ContentContext is not { } origin || model.Preview.SelectedImage is not { } image)
            return Task.CompletedTask;
        return OpenCapturedFeatureAsync(key, token => history ? featureEntries!.NativeMailHistory!(this, origin, image, token) :
            featureEntries!.NativeMail!(this, origin, image, null, token));
    }
    /// <summary>Ответ использует исходные изображение и контекст окна истории, а не позднейший основной выбор.</summary>
    internal Task OpenNativeMailResponseAsync(DocView.Domain.DocumentReadContext origin, DocView.Domain.DocumentImageMetadata image,
        DocView.Domain.MailResponseContext response) => featureEntries?.NativeMail is not { } factory || response.ImageId != image.ImageId
        ? Task.CompletedTask : OpenCapturedFeatureAsync("Mail", token => factory(this, origin, image, response, token));
    /// <summary>Фиксирует неизменный источник до передачи управления; закрытие родителя наблюдает создание и фактическое завершение ребёнка.</summary>
    private Task OpenCapturedFeatureAsync(string key, Func<CancellationToken, Task<Window>> factory)
    {
        if (closing) return Task.CompletedTask;
        if (featureWindows.TryGetValue(key, out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureConstructions.TryGetValue(key, out var pending) && !pending.IsCompleted) return pending;
        if (featureWindows.Count + featureConstructions.Count(entry => !entry.Value.IsCompleted) >= 6) return Task.CompletedTask;
        // Активируем только внутри задачи создания: окружающая область не проникает в посторонние команды интерфейса.
        bool deferredFax = key.StartsWith("Fax", StringComparison.Ordinal) || key.StartsWith("ExternalFax", StringComparison.Ordinal);
        var budget = deferredFax ? null : new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(1), activate: false);
        var deadline = budget is null ? CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token) :
            CancellationTokenSource.CreateLinkedTokenSource(startupLifetime.Token, budget.Token);
        if (deferredFax) deadline.CancelAfter(TimeSpan.FromMinutes(1));
        featureAdmission.Add(key, deadline);
        var construction = OpenAsync(); featureConstructions[key] = construction; return construction;
        async Task OpenAsync()
        {
            await Task.Yield();
            using var activation = budget?.Activate();
            try
            {
                deadline.Token.ThrowIfCancellationRequested();
                var window = await factory(deadline.Token);
                // Создание только читает зафиксированные сведения. Регистрируем владение до уступки управления или показа.
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                featureWindows.Add(key, (window, closed.Task));
                window.Closed += (_, _) => { if (featureWindows.TryGetValue(key, out var owner) && ReferenceEquals(owner.View, window)) featureWindows.Remove(key); closed.TrySetResult(); };
                if (closing || deadline.IsCancellationRequested)
                { window.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); deadline.Token.ThrowIfCancellationRequested(); }
                else
                {
                    try { window.Show(); }
                    catch { window.Close(); await closed.Task.WaitAsync(TimeSpan.FromMinutes(3)); throw; }
                }
            }
            finally { featureAdmission.Remove(key); featureConstructions.Remove(key); deadline.Dispose(); budget?.Dispose(); }
        }
    }
    private Task OpenFeatureAsync(string key, Func<Window, Window>? factory)
    {
        if (closing || factory is null) return Task.CompletedTask;
        if (featureWindows.TryGetValue(key, out var current)) { current.View.Activate(); return Task.CompletedTask; }
        if (featureConstructions.TryGetValue(key, out var pending) && !pending.IsCompleted) return pending;
        if (featureWindows.Count + featureConstructions.Count(entry => !entry.Value.IsCompleted) >= 6) return Task.CompletedTask;
        var window = factory(this);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        featureWindows.Add(key, (window, closed.Task));
        window.Closed += (_, _) => { featureWindows.Remove(key); closed.TrySetResult(); };
        window.Show(); return Task.CompletedTask;
    }
    /// <summary>Неуспешное завершение ребёнка оставляет тех же ребёнка и родителя открытыми для явного повторного закрытия.</summary>
    private async Task CloseFeatureWindowsAsync()
    {
        foreach (var admission in featureAdmission.Values.ToArray()) admission.Cancel();
        foreach (var pending in featureConstructions.ToArray())
            try { await pending.Value; }
            catch (OperationCanceledException) { }
            catch (Exception) when (!featureWindows.ContainsKey(pending.Key)) { /* Неудачная фиксация только для чтения не владеет окном. */ }
        foreach (var owned in featureWindows.Values.ToArray())
        {
            owned.View.Close();
            await owned.Closed.WaitAsync(TimeSpan.FromMinutes(3));
        }
    }
}
