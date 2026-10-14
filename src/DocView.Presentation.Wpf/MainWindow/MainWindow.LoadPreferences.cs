using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private PreviewLoadPreferenceBinding? loadPreferences;
    private MenuItem? loadPreferencesEntry;
    private DocumentLoadSettingsWindow? loadPreferencesWindow;
    internal void AttachLoadPreferences()
    {
        if (closing || loadPreferencesEntry is not null) return;
        var menu = FindLinkPreferenceMenu(this, "Menu.Settings"); if (menu is null) return;
        if (loadPreferencesEntry is null)
        {
            var existing = FindLinkPreferenceMenu(this, "Menu.DocumentLoadSettings");
            var item = existing ?? new MenuItem { Header = "Изображения документа..." }; AutomationProperties.SetAutomationId(item, "Menu.DocumentLoadSettings");
            DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty);
            item.Command = shell.Register("Menu.DocumentLoadSettings", OpenLoadPreferencesAsync); item.IsEnabled = true;
            if (existing is null) menu.Items.Add(item); loadPreferencesEntry = item;
        }
        if (model.Preview is { } preview) loadPreferences = new(preview, display, true, () => !closing);
        workspace.PropertyChanged += InitializeLoadPreferences; InitializeLoadPreferences(this, new(null));
        AttachBarcodeInput();
    }
    private void InitializeLoadPreferences(object? sender, PropertyChangedEventArgs args)
    {
        if (!displayReady || closing) return;
        loadPreferences?.Initialize(); contentSurface?.AttachLoadPreferences(display, true);
        workspace.PropertyChanged -= InitializeLoadPreferences;
    }
    private Task OpenLoadPreferencesAsync()
    {
        if (closing || !displayReady) return Task.CompletedTask;
        if (loadPreferencesWindow is { } existing) { existing.Activate(); return Task.CompletedTask; }
        var window = new DocumentLoadSettingsWindow(display.Current.Layout, display.CanPersist, ConfirmLoadPreferences) { Owner = this };
        loadPreferencesWindow = window; window.Closed += (_, _) => { if (ReferenceEquals(loadPreferencesWindow, window)) loadPreferencesWindow = null; };
        window.Show(); return Task.CompletedTask;
    }
    private void ConfirmLoadPreferences(DocumentLoadSettingsDraft draft)
    {
        if (closing) return;
        display.SetLayout(draft.Build(display.Current.Layout)); messagePlacement = display.Current.Layout.MessagePlacement;
        barcodeInput.Reset();
        ApplyMessagePlacement(); loadPreferences?.Apply(); contentSurface?.ApplyLoadPreferences();
    }
    internal void DetachLoadPreferences()
    {
        DetachBarcodeInput();
        workspace.PropertyChanged -= InitializeLoadPreferences; loadPreferences?.Dispose(); loadPreferences = null;
        contentSurface?.DetachLoadPreferences();
        if (loadPreferencesEntry?.Parent is MenuItem menu) menu.Items.Remove(loadPreferencesEntry);
        loadPreferencesEntry = null; loadPreferencesWindow = null;
    }
}
