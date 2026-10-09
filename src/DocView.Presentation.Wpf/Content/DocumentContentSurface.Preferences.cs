using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentContentSurface
{
    private WorkspaceDisplayViewModel? preferenceOwner;
    private Button? webPreference;
    private bool captureMainDefaults;
    internal void AttachLoadPreferences(WorkspaceDisplayViewModel owner, bool main)
    {
        if (closing || preferenceOwner is not null) return;
        preferenceOwner = owner; captureMainDefaults = main;
        var button = new Button { Content = "Электронная форма", ToolTip = "Электронная форма", Height = 23, Padding = new(4, 1, 4, 1), Margin = new(3, 0, 2, 0) };
        AutomationProperties.SetAutomationId(button, "Preview.ShowWeb"); DesktopLanguagePresentation.Mark(button, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(button, ToolTipProperty);
        button.Command = preview.ToggleWebCommand;
        toolbar.Children.Add(button); webPreference = button;
        preview.WebPreferenceConfirmed += WebPreferenceConfirmed;
        Unloaded += LoadPreferencesUnloaded;
        ApplyLoadPreferences();
    }
    private void WebPreferenceConfirmed(object? sender, EventArgs args)
    {
        if (!closing && captureMainDefaults && preview.SelectedVariant is { } target && preferenceOwner is { } owner)
        { owner.SetLayout(owner.Current.Layout with { ShowWebPanel = target.Kind == ContentVariantKind.ElectronicData });
            preview.ApplyLoadPreferences(owner.Current.Layout, owner.Current.LastViewport); }
    }
    internal void ApplyLoadPreferences()
    { if (preferenceOwner is not null) editorSurface?.ApplyAnnotationPreference(preferenceOwner.Current.Layout.ShowNoteBar); }
    private void LoadPreferencesUnloaded(object sender, RoutedEventArgs args) => DetachLoadPreferences();
    internal void DetachLoadPreferences()
    {
        preview.WebPreferenceConfirmed -= WebPreferenceConfirmed;
        Unloaded -= LoadPreferencesUnloaded;
        if (webPreference is not null) toolbar.Children.Remove(webPreference);
        webPreference = null; preferenceOwner = null;
    }
}
