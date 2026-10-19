using System.IO;
using System.Windows;
using System.Windows.Controls;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Собственный редактор типизированной дочерней формы и ответа; переход не означает успешное сохранение.</summary>
internal sealed class TypedElectronicFormWindow60 : Window, IOwnedLookupWindow
{
    private readonly IElectronicFormDisplay browser;
    private readonly CancellationTokenSource lifetime = new();
    private readonly ILogger logger;
    private Task opening = Task.CompletedTask;
    private Task? closing;
    private bool allowClose;
    internal TypedElectronicFormWindow60(Uri address, string caption, ILogger logger)
    {
        this.logger = logger;
        Title = caption; Width = 1000; Height = 750; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        LegacyParityVisuals.Dialog(this);
        var root = new DockPanel(); var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
        var content = new ContentControl(); root.Children.Add(content); Content = root;
        browser = new ElectronicFormDisplay(content, Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { address.GetLeftPart(UriPartial.Authority) }, logger);
        browser.StateChanged += state => { if (state != ElectronicFormDisplayState.Loaded) status.Text = "Не удалось загрузить электронную форму."; };
        Loaded += (_, _) => opening = OpenAsync();
        Closing += (_, args) => { if (!allowClose) { args.Cancel = true; _ = CloseOwnedAsync(); } };
        async Task OpenAsync()
        {
            try { await browser.ShowDocumentAsync(address, lifetime.Token); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error) { logger.LogWarning(error, "Typed electronic form failed"); status.Text = "Не удалось открыть электронную форму."; }
        }
    }
    public Task CloseOwnedAsync() => closing ??= CloseCoreAsync();
    private async Task CloseCoreAsync()
    {
        lifetime.Cancel(); await opening;
        try { await browser.ClearAsync(CancellationToken.None); }
        catch (Exception error) { logger.LogWarning(error, "Typed electronic form browser shutdown failed"); }
        finally { allowClose = true; Close(); lifetime.Dispose(); }
    }
}
