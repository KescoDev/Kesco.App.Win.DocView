using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private MessageSettingsViewModel? messagePreferences;
    internal MessageSettingsViewModel? ConfirmedMessagePreferences => messagePreferences;
    private MessageSettingsWindow? messageSettingsWindow;
    /// <summary>Независимое расширение, устанавливающее только ранее недоступную общую команду.</summary>
    internal void AttachMessagePreferences(MessageSettingsViewModel? preferences)
    {
        if (preferences is null || messagePreferences is not null || closing) return;
        var item = FindMessageSettings(this);
        if (item is null || item.Command is not null) return; // Не заменяем существующее работающее подключение команд.
        messagePreferences = preferences;
        item.Command = shell.Register("Menu.MessageSettings", OpenMessageSettingsAsync); item.IsEnabled = true;
        preferences.Changed += MessagePreferencesChanged;
        Closed += DetachMessagePreferences;
    }
    private static MenuItem? FindMessageSettings(DependencyObject root)
    {
        if (root is MenuItem item && AutomationProperties.GetAutomationId(item) == "Menu.MessageSettings") return item;
        if (root is DataGrid || root is ItemsControl { ItemsSource: not null }) return null;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency && FindMessageSettings(dependency) is { } found) return found;
        return null;
    }
    private void MessagePreferencesChanged(object? sender, EventArgs e)
    {
        if (!closing && messagePreferences?.Current is { } preferences)
        {
            model.ReadMarks?.ApplyPreferences(new MessageReadOptions(preferences.ReadTimeout));
            UpdateMessageNoticePolicy(preferences.NotifyMessage);
        }
    }
    private async Task OpenMessageSettingsAsync()
    {
        if (closing || messagePreferences is null) return;
        if (messageSettingsWindow is { } existing) { existing.Activate(); return; }
        await messagePreferences.ReloadAsync();
        if (closing) return;
        var window = new MessageSettingsWindow(messagePreferences, signaturePanelFactory is not null) { Owner = this };
        messageSettingsWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(messageSettingsWindow, window)) messageSettingsWindow = null; };
        window.Show();
    }
    private void DetachMessagePreferences(object? sender, EventArgs e)
    {
        Closed -= DetachMessagePreferences;
        if (messagePreferences is not null) messagePreferences.Changed -= MessagePreferencesChanged;
        messagePreferences = null; messageSettingsWindow = null;
    }
}
