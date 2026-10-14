using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    internal async Task OpenCapturedFiles60Async(IReadOnlyList<string> paths, Func<bool> current)
    {
        var captured = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (closing || !current() || editingResources is not DocumentEditingRuntime runtime) return;
        foreach (string path in captured)
        {
            if (closing || !current()) return;
            await runtime.OpenLocalWindow60Async(path, this, startupLifetime.Token);
        }
    }

    internal async Task ShowCapturedFileProperties60Async(string path, Func<bool> current)
    {
        if (closing || !current() || editingResources is not DocumentEditingRuntime runtime) return;
        path = Path.GetFullPath(path);
        DocumentEditorViewModel? temporary = null;
        try
        {
            var editor = string.Equals(path, externalFilePath, StringComparison.OrdinalIgnoreCase) && externalEditor is { IsClosed: false }
                ? externalEditor : temporary = await runtime.OpenLocalFileAsync(path, this, startupLifetime.Token);
            if (closing || !current()) return;
            var facts = await Task.Run(() =>
            {
                var file = new FileInfo(path);
                return (file.Length, file.CreationTime, file.LastWriteTime);
            }, startupLifetime.Token);
            if (closing || !current()) return;
            var window = new Window { Owner = this, Title = "Свойства изображения", Width = 480,
                SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            LegacyParityVisuals.Dialog(window);
            AutomationProperties.SetAutomationId(window, "External.FileProperties");
            var panel = new StackPanel { Margin = new Thickness(12) };
            void Field(string name, string value)
            {
                panel.Children.Add(new TextBlock { Text = name, Margin = new Thickness(0, 5, 0, 0) });
                panel.Children.Add(new TextBox { Text = value, IsReadOnly = true, BorderThickness = new Thickness(0), TextWrapping = TextWrapping.Wrap });
            }
            Field("Файл", path); Field("Размер файла", $"{facts.Length:N0} байт");
            Field("Создан", facts.CreationTime.ToString()); Field("Изменён", facts.LastWriteTime.ToString());
            Field("Формат", Path.GetExtension(path).TrimStart('.').ToUpperInvariant());
            Field("Страниц", editor.Pages.Count.ToString()); Field("Страница", editor.CurrentPageNumber.ToString());
            if ((editor.ActivePage ?? editor.Pages.FirstOrDefault()) is { } page)
            {
                var geometry = page.Geometry;
                Field("Размер страницы", $"{geometry.Width:N0} × {geometry.Height:N0} ({geometry.Space})");
                Field("Разрешение", geometry.DpiX is { } x && geometry.DpiY is { } y ? $"{x:N0} × {y:N0} DPI" : "Не задано");
            }
            var close = new Button { Content = "Закрыть", IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(12, 3, 12, 3) };
            close.Click += (_, _) => window.Close(); panel.Children.Add(close); window.Content = panel; window.Show();
        }
        finally { if (temporary is not null) await temporary.DisposeAsync(); }
    }
}
