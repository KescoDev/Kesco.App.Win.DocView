using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly OperatorLanguageViewModel? language;
    private OperatorLanguageWindow? languageWindow;
    private async Task OpenLanguageAsync()
    {
        if (language is null || closing) return;
        if (languageWindow is { } existing) { existing.Activate(); return; }
        await language.ReloadAsync();
        if (closing) return;
        var window = new OperatorLanguageWindow(language) { Owner = this };
        languageWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(languageWindow, window)) languageWindow = null; };
        window.Show();
    }
}
