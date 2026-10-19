using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Browser.Wpf;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Исходная страница Changes только для чтения, собственные браузер и закрытие и явная проверка настроенного источника.</summary>
internal sealed class StartupNewsWindow : Window
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly IStartupNewsReader? reader;
    private readonly IReadOnlySet<string> origins;
    private readonly ILogger logger;
    private readonly TextBlock status;
    private readonly ContentControl content;
    private NativeBrowserView? browser;
    private Task initial = Task.CompletedTask;
    private Task? closing;
    private bool allowClose;
    internal StartupNewsWindow(IStartupNewsReader? reader, IReadOnlySet<string> origins, ILogger logger)
    {
        this.reader = reader; this.origins = origins; this.logger = logger;
        LegacyParityVisuals.Dialog(this); Title = "Что нового"; Width = 680; Height = 500; MinWidth = 480; MinHeight = 300; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Settings.News.Window"); DesktopLanguagePresentation.Mark(this, TitleProperty);
        var panel = new DockPanel { Margin = new Thickness(10) }; Content = panel;
        var close = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0), IsDefault = true, IsCancel = true });
        AutomationProperties.SetAutomationId(close, "Settings.News.Close"); DesktopLanguagePresentation.Mark(close, ContentControl.ContentProperty); DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap }; AutomationProperties.SetAutomationId(status, "Settings.News.Status"); DockPanel.SetDock(status, Dock.Top); panel.Children.Add(status);
        content = new(); AutomationProperties.SetAutomationId(content, "Settings.News.Browser"); DialogCaptions.Name(content, "Что нового"); panel.Children.Add(content);
        close.Click += (_, _) => Close(); Loaded += (_, _) => { if (closing is null) initial = LoadAsync(); };
    }
    private async Task LoadAsync()
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            if (reader is null || origins.Count == 0) { Unavailable(); return; }
            string? value = await reader.ReadChangesAddressAsync(deadline.Token); deadline.Token.ThrowIfCancellationRequested();
            string host = Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe");
            if (value?.Length > 4096 || !Uri.TryCreate(value, UriKind.Absolute, out var address) || !BrowserOrigins.Allows(address.AbsoluteUri, origins) || !File.Exists(host))
            { Unavailable(); return; }
            browser = new(host, logger); content.Content = browser; await browser.ShowAsync(address, origins, null, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { logger.LogWarning("Startup news unavailable ({ExceptionType})", error.GetType().Name); Unavailable(); }
    }
    private void Unavailable() => DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, "Страница изменений недоступна в текущем окружении.");
    internal Task CloseOwnedAsync() => closing ??= CloseCoreAsync();
    private async Task CloseCoreAsync()
    {
        await Task.Yield(); // Устанавливаем принадлежащую владельцу задачу закрытия до синхронных обработчиков Closed.
        lifetime.Cancel(); IsEnabled = false; await initial;
        if (browser is not null) { await browser.DisposeAsync(); content.Content = null; browser = null; }
        lifetime.Dispose(); allowClose = true; Close();
    }
    protected override async void OnClosing(CancelEventArgs args)
    { base.OnClosing(args); if (allowClose) return; args.Cancel = true; await CloseOwnedAsync(); }
}
