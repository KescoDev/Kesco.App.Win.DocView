using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Windows;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Подключение обнаружения источников и навигации с сохранением существующих реальных дочерних операций сохранения, факса, просмотра и почты.</summary>
internal sealed class NativeExternalFolders
{
    private readonly List<(Window View, Task Closed)> children = [];
    private ExternalFoldersWindow? window;
    private bool stopping;
    internal static Task<Window> CreateAsync(Window owner, int actor, ExternalContextLocation location,
        ExternalFolderCatalog catalog, ExternalDirectoryAccess directories, string? scanner,
        Func<Window, AuthorizedFaxFolder, string, CancellationToken, Task<Window>> fax,
        Func<Window, string, IncomingFolderKind, Window> incoming, ILogger logger, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (actor <= 0) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        var desktop = new NativeExternalFolders();
        var model = new ExternalContextProjection(location, ReadAsync, OpenAsync);
        string caption = location.Kind switch
        {
            LegacyWorkspaceContext.FaxIn => "Входящие факсы", LegacyWorkspaceContext.FaxOut => "Исходящие факсы",
            LegacyWorkspaceContext.Scaner => "Сканированные документы", _ => "Папка документов"
        };
        desktop.window = new(model, caption, desktop.ReleaseAsync) { Owner = owner };
        return Task.FromResult<Window>(desktop.window);

        async Task<ExternalContextPage> ReadAsync(ExternalContextLocation current, CancellationToken cancellation)
        {
            try
            {
                if (current.Kind is LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut)
                {
                    var page = await catalog.ReadFaxAsync(actor, current.Kind == LegacyWorkspaceContext.FaxIn ? FaxDirection.Incoming : FaxDirection.Outgoing,
                        current.Offset, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru", cancellation);
                    return new(page.Items.Select(folder => new ExternalContextEntry(folder.Caption, Fax: folder)).ToImmutableArray(), null, page.HasMore);
                }
                string path = current.Path ?? (current.Kind == LegacyWorkspaceContext.Scaner
                    ? await catalog.ResolveScannerAsync(actor, scanner, cancellation)
                    : throw new DeliveryRefusalException(DeliveryIssue.Invalid));
                if (!Path.IsPathFullyQualified(path)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
                await using var source = directories.Open(path, Kind(current.Kind));
                var folders = await ((IIncomingFolderBrowser)source).ReadDirectoriesAsync(current.Continuation, cancellation);
                return new(folders.Items.Select(folder => new ExternalContextEntry(folder.Name, folder.Name)).ToImmutableArray(),
                    path, folders.Continuation is not null, folders.Continuation);
            }
            catch (Exception error) { Log(error, "ReadFolders", current.Kind); throw; }
        }
        async Task OpenAsync(ExternalContextLocation current, ExternalContextEntry? selected, CancellationToken cancellation)
        {
            if (desktop.stopping || desktop.children.Count >= 6) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            Window? child = null;
            try
            {
                if (current.Kind is LegacyWorkspaceContext.FaxIn or LegacyWorkspaceContext.FaxOut)
                {
                    var captured = selected?.Fax ?? throw new DeliveryRefusalException(DeliveryIssue.Invalid);
                    string root = await catalog.ResolveFaxAsync(actor, captured, cancellation);
                    child = await fax(desktop.window!, captured, root, cancellation);
                }
                else
                {
                    string root = current.Path ?? throw new DeliveryRefusalException(DeliveryIssue.Invalid);
                    if (!await directories.CanReadAsync(root, Kind(current.Kind), cancellation)) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
                    cancellation.ThrowIfCancellationRequested();
                    child = incoming(desktop.window!, root, Kind(current.Kind));
                }
                var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var owned = (child, finished.Task); desktop.children.Add(owned);
                child.Closed += (_, _) => { desktop.children.Remove(owned); finished.TrySetResult(); };
                if (desktop.stopping || cancellation.IsCancellationRequested)
                { child.Close(); await finished.Task.WaitAsync(TimeSpan.FromMinutes(3)); cancellation.ThrowIfCancellationRequested(); }
                else child.Show();
            }
            catch (Exception error) { Log(error, "OpenSource", current.Kind); throw; }
        }
        void Log(Exception error, string phase, LegacyWorkspaceContext context)
        {
            try { logger.LogWarning(error, "External folder {Context} {Phase} failed with {ExceptionType}", context, phase, error.GetType().Name); } catch { }
        }
    }
    private static IncomingFolderKind Kind(LegacyWorkspaceContext context) => context == LegacyWorkspaceContext.Scaner ? IncomingFolderKind.Scanner : IncomingFolderKind.SystemFolder;
    private async ValueTask ReleaseAsync()
    {
        stopping = true;
        foreach (var child in children.ToArray()) { child.View.Close(); await child.Closed.WaitAsync(TimeSpan.FromMinutes(3)); }
    }
}
