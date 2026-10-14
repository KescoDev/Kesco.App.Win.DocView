using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private MenuItem? linkPreferencesEntry;
    private DocumentLinkSettingsWindow? linkPreferencesWindow;
    internal void AttachLinkPreferences()
    {
        if (closing || linkPreferencesEntry is not null) return;
        var settings = FindLinkPreferenceMenu(this, "Menu.Settings"); if (settings is null) return;
        var existing = FindLinkPreferenceMenu(this, "Menu.LinkSettings");
        var item = existing ?? new MenuItem { Header = "Отображения связей..." }; AutomationProperties.SetAutomationId(item, "Menu.LinkSettings");
        DesktopLanguagePresentation.Mark(item, HeaderedItemsControl.HeaderProperty);
        item.Command = shell.Register("Menu.LinkSettings", OpenLinkPreferencesAsync);
        item.IsEnabled = true; if (existing is null) settings.Items.Add(item); linkPreferencesEntry = item;
        workspace.PropertyChanged += InitializeLinkPreferences; InitializeLinkPreferences(this, new(null));
    }
    private void InitializeLinkPreferences(object? sender, PropertyChangedEventArgs args)
    {
        if (!displayReady || closing) return;
        workspace.Catalog.ConfigureLinkDisplayPreferences(display.Current.Links ?? new());
        workspace.PropertyChanged -= InitializeLinkPreferences;
    }
    private Task OpenLinkPreferencesAsync()
    {
        if (closing || !displayReady) return Task.CompletedTask;
        if (linkPreferencesWindow is { } existing) { existing.Activate(); return Task.CompletedTask; }
        var window = new DocumentLinkSettingsWindow(display.Current.Links ?? new(), display.CanPersist, ConfirmLinkPreferences) { Owner = this };
        linkPreferencesWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(linkPreferencesWindow, window)) linkPreferencesWindow = null; };
        window.Show(); return Task.CompletedTask;
    }
    private void ConfirmLinkPreferences(DocumentLinkDisplayPreference value)
    {
        if (closing) return;
        display.SetLinkPreferences(value); workspace.Catalog.ConfigureLinkDisplayPreferences(value);
    }
    private static MenuItem? FindLinkPreferenceMenu(DependencyObject root, string id)
    {
        if (root is MenuItem item && AutomationProperties.GetAutomationId(item) == id) return item;
        if (root is DataGrid || root is ItemsControl { ItemsSource: not null }) return null;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency && FindLinkPreferenceMenu(dependency, id) is { } found) return found;
        return null;
    }
    internal void DetachLinkPreferences()
    {
        workspace.PropertyChanged -= InitializeLinkPreferences;
        if (linkPreferencesEntry?.Parent is MenuItem settings) settings.Items.Remove(linkPreferencesEntry);
        linkPreferencesEntry = null; linkPreferencesWindow = null;
    }
}
