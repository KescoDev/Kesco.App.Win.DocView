using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private Task filePropertiesOperation60 = Task.CompletedTask;
    private Task filePropertiesPreparation60 = Task.CompletedTask;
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

    internal Task ShowCapturedFileProperties60Async(string path, Func<bool> current)
    {
        if (!filePropertiesPreparation60.IsCompleted) return filePropertiesPreparation60;
        return filePropertiesPreparation60 = ShowCapturedFilePropertiesCore60Async(path, current);
    }

    private async Task ShowCapturedFilePropertiesCore60Async(string path, Func<bool> current)
    {
        if (closing || !current() || editingResources is not DocumentEditingRuntime runtime) return;
        path = Path.GetFullPath(path);
        var capturedFolder = externalFolder;
        bool scanner = externalFolderKind == IncomingFolderKind.Scanner;
        DocumentEditorViewModel? temporary = null;
        try
        {
            var editor = string.Equals(path, externalFilePath, StringComparison.OrdinalIgnoreCase) && externalEditor is { IsClosed: false }
                ? externalEditor : temporary = await runtime.OpenLocalFileAsync(path, this, startupLifetime.Token);
            if (closing || !current()) return;
            var facts = await LocalImageFileProperties60.ReadAsync(path, startupLifetime.Token);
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
            Field("Файл", path); Field("Размер файла", $"{facts.Bytes:N0} байт");
            Field("Создан", facts.CreatedUtc.ToLocalTime().ToString()); Field("Изменён", facts.WrittenUtc.ToLocalTime().ToString());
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
            if (scanner)
            {
                var description = new TextBox { Text = ScanFileMetadata.Parse(Path.GetFileName(path), facts.CreatedUtc.Year)?.Description ?? "", MaxLength = 200 };
                panel.Children.Add(new TextBlock { Text = "Описание", Margin = new Thickness(0, 8, 0, 0) }); panel.Children.Add(description);
                AutomationProperties.SetAutomationId(description, "External.FileProperties.Description");
                var save = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 3, 12, 3) };
                AutomationProperties.SetAutomationId(save, "External.FileProperties.Apply"); panel.Children.Add(save);
                var failure = new TextBlock { TextWrapping = TextWrapping.Wrap }; panel.Children.Add(failure);
                bool applying = false;
                window.Closing += (_, args) => { if (applying) args.Cancel = true; };
                async Task ApplyAsync()
                {
                    if (applying || closing || !current() || !ReferenceEquals(capturedFolder, externalFolder)) return;
                    applying = true; save.IsEnabled = close.IsEnabled = false;
                    long directoryRevision = directorySelectionRevision;
                    bool ownsOpening = false;
                    try
                    {
                        _ = LocalImageFileProperties60.ScanRenameTarget(facts, description.Text);
                        if (runtime.HasLocalWindow60(path)) throw new InvalidOperationException("Закройте отдельное окно этого файла перед изменением описания.");
                        if (!await CloseExternalFileAsync(startupLifetime.Token) || closing || !current() || directoryRevision != directorySelectionRevision || !ReferenceEquals(capturedFolder, externalFolder)) return;
                        if (externalOpening) return;
                        externalOpening = ownsOpening = true; UpdateState();
                        string renamed = await LocalImageFileProperties60.RenameScanAsync(facts, description.Text, startupLifetime.Token);
                        externalOpening = ownsOpening = false;
                        if (!closing && workspace.IsExternalFile && directoryRevision == directorySelectionRevision && ReferenceEquals(capturedFolder, externalFolder))
                        {
                            await RefreshExternalDirectoryAsync();
                            if (!closing && workspace.IsExternalFile && ReferenceEquals(capturedFolder, externalFolder) && !externalOpening && externalFilePath is null)
                                await OpenExternalFileAsync(renamed, startupLifetime.Token);
                        }
                        applying = false; window.Close();
                    }
                    catch (OperationCanceledException) when (closing) { }
                    catch (Exception error) { failure.Text = error.Message; }
                    finally
                    {
                        if (ownsOpening) externalOpening = false;
                        if (!closing && workspace.IsExternalFile && ReferenceEquals(capturedFolder, externalFolder)) { ShowFolderList(); UpdateFolderList(); }
                        applying = false; save.IsEnabled = close.IsEnabled = true; UpdateState();
                    }
                }
                save.Click += async (_, _) => { if (!applying && filePropertiesOperation60.IsCompleted) await (filePropertiesOperation60 = ApplyAsync()); };
            }
            close.Click += (_, _) => window.Close(); panel.Children.Add(close); window.Content = panel; window.Show();
        }
        finally { if (temporary is not null) await temporary.DisposeAsync(); }
    }
}
