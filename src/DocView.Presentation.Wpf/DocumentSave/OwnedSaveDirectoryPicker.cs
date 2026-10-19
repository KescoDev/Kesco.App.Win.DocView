using System.Collections.Immutable;
using System.Windows;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Владеет существующими отложенными окнами каталогов и ожидает фактическое закрытие до закрытия владельца сохранения.</summary>
internal sealed class OwnedSaveDirectoryPicker(Window owner, PagedSaveDirectoryViewModel directory, ILogger logger) : IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task? active;
    private IOwnedLookupWindow? child;
    private bool stopping;

    internal Task<LookupEntry?> TypeAsync() => RunAsync(async token =>
    {
        var window = new DocumentTypePickerWindow(directory.CreateTypePicker(), showSearchOptions: false) { Owner = owner };
        child = window;
        try
        {
            var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token);
            return (await shown)?.Entry;
        }
        finally { await window.CloseOwnedAsync(); child = null; }
    });

    internal Task<IReadOnlyList<LookupEntry>?> PersonsAsync(ImmutableArray<int> selected) => RunAsync<IReadOnlyList<LookupEntry>?>(async token =>
    {
        var model = directory.CreatePersonPicker(selected); var window = new LookupWindow(model) { Owner = owner };
        child = window;
        try
        {
            var shown = window.PickAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token);
            return await shown is null ? null : model.Selected.Where(row => row.Id is > 0)
                .Select(row => new LookupEntry(row.Id!.Value, row.Caption)).ToArray();
        }
        finally { await window.CloseOwnedAsync(); child = null; }
    });

    internal Task<LookupEntry?> StorageAsync(int? selected) => RunAsync<LookupEntry?>(async token =>
    {
        var window = new StoragePickerWindow(directory.CreateStoragePicker(), selected) { Owner = owner };
        child = window;
        try
        {
            var shown = window.ChooseAsync(); await OwnedWindowRequest.ObserveAsync(window, shown, token);
            return await shown is { } row ? new(row.Id, row.Caption) : null;
        }
        finally { await window.CloseOwnedAsync(); child = null; }
    });

    private Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action)
    {
        owner.Dispatcher.VerifyAccess();
        if (stopping || active is { IsCompleted: false }) throw new InvalidOperationException("Directory owner is unavailable.");
        var operation = ObserveAsync(action); active = operation; return operation;
    }

    private async Task<T> ObserveAsync<T>(Func<CancellationToken, Task<T>> action)
    {
        owner.IsEnabled = false;
        try { return await action(lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return default!; }
        catch (Exception failure)
        {
            logger.LogWarning(new EventId(2454, "SaveDirectoryPickerFailure"), failure,
                "Save directory selection failed with {ExceptionType}", failure.GetType().Name);
            return default!;
        }
        finally { if (!stopping) owner.IsEnabled = true; }
    }

    public async ValueTask DisposeAsync()
    {
        if (!stopping) { stopping = true; lifetime.Cancel(); }
        if (active is { } operation) await operation;
        // Ошибка очистки дочернего элемента сохраняет владение и повторяется здесь; не объявляем закрытие родителя при живом ребёнке.
        if (child is { } retained) { await retained.CloseOwnedAsync(); child = null; }
        lifetime.Dispose();
    }
}
