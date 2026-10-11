using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Diagnostics;

internal static class PathDialogProof
{
    internal static int Run(string root)
    {
        var checks = new List<string>(); string? failure = null; int code = 1;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "DocView owned path dialog regression", Width = 460, Height = 180 };
        var assembly = Assembly.Load("DocView.Presentation.Wpf");
        window.Loaded += async (_, _) =>
        {
            try
            {
                var state = new PathState { Path = root };
                var text = new TextBox { DataContext = state };
                text.SetBinding(TextBox.TextProperty, new Binding(nameof(state.Path))
                    { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
                var row = (DockPanel)Invoke("FilesystemPathField", "WithFolderPicker", window, text, "Proof.Browse")!;
                window.Content = row; window.UpdateLayout();
                var button = (Button)row.Children[0];
                Require(AutomationProperties.GetAutomationId(button) == "Proof.Browse"
                    && AutomationProperties.GetName(button).Length > 0 && button.Content is Image, "AccessibleCompactFolderButton");
                row.IsEnabled = false; Require(!button.IsEnabled && !text.IsEnabled, "DisabledOwnerDisablesBrowseAndInput");
                row.IsEnabled = true;
                var ownerHandle = new WindowInteropHelper(window).Handle;
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
                {
                    var selection = Task.Run(() => AcceptOwnedDialog(root, "Выберите папку назначения", ownerHandle, deadline.Token));
                    string? accepted;
                    try { accepted = (string?)Invoke("CancellableEditorFilePicker", "SelectFolder", window, deadline.Token, root); }
                    catch { await selection; throw; }
                    await selection;
                    Require(string.Equals(accepted?.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase), "ActualOwnedFolderDialogAcceptedPath");
                }
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
                    ExpectCancel(() => Invoke("CancellableEditorFilePicker", "SelectFolder", window, deadline.Token, root));
                Require(text.Text == root && state.Path == root && BindingOperations.IsDataBound(text, TextBox.TextProperty),
                    "ActualFolderDialogCancellationPreservesPathAndBinding");
                text.SetCurrentValue(TextBox.TextProperty, Path.Combine(root, "chosen"));
                text.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Require(state.Path == text.Text && BindingOperations.IsDataBound(text, TextBox.TextProperty), "AcceptedPathBindingContract");
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
                    ExpectCancel(() => Invoke("CancellableEditorFilePicker", "Select", window, deadline.Token, "Выбрать изображение"));
                checks.Add("ExistingOwnedOpenDialogCancellation");
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
                    ExpectCancel(() => Invoke("CancellableEditorFilePicker", "SaveReport", window, deadline.Token));
                checks.Add("ActualOwnedSaveDialogCancellation");
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
                {
                    string report = Path.Combine(root, "accepted-report.json");
                    var selection = Task.Run(() => AcceptOwnedDialog(report, "Сохранить JSON отчёт", ownerHandle, deadline.Token));
                    string? accepted;
                    try { accepted = (string?)Invoke("CancellableEditorFilePicker", "SaveReport", window, deadline.Token); }
                    catch { await selection; throw; }
                    await selection;
                    Require(string.Equals(accepted, report, StringComparison.OrdinalIgnoreCase), "ActualOwnedReportDialogAcceptedPath");
                    File.WriteAllText(accepted!, "{\"ControlledFixture\":true}");
                    Require(File.ReadAllText(report) == "{\"ControlledFixture\":true}", "ControlledLocalJsonPublication");
                }
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2)))
                {
                    var task = (Task<string?>)Invoke("ManagementReportFilePicker", "SelectAsync", deadline.Token)!;
                    try { await task; throw new InvalidOperationException("Expected cancellation"); }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
                }
                checks.Add("ActualConsoleStaSaveDialogCancellation");
                code = 0;
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                File.WriteAllText(Path.Combine(root, "path-dialog-proof.json"), JsonSerializer.Serialize(new
                    { Success = code == 0, Checks = checks, Failure = failure, ActualWpf = true, ActualNativeDialogs = true,
                        PhysicalInput = false, ActualFilePublication = code == 0, PublicationKind = "Owned synthetic JSON only", Sql = false }));
                window.Close(); app.Shutdown(code);
            }
            object? Invoke(string type, string method, params object[] arguments)
                => assembly.GetType("DocView.Presentation.Wpf." + type, true)!
                    .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, arguments);
            void Require(bool condition, string check)
            { if (!condition) throw new InvalidOperationException(check); checks.Add(check); }
            static void ExpectCancel(Action action)
            {
                try { action(); throw new InvalidOperationException("Expected native dialog cancellation"); }
                catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException) { }
            }
        };
        app.Run(window); return code;
    }
    public sealed class PathState { public string Path { get; set; } = ""; }
    private static async Task AcceptOwnedDialog(string path, string title, IntPtr owner, CancellationToken token)
    {
        AutomationElement? dialog = null;
        while (dialog is null)
        {
            token.ThrowIfCancellationRequested();
            var condition = new AndCondition(
                new PropertyCondition(AutomationElement.ProcessIdProperty, Environment.ProcessId),
                new PropertyCondition(AutomationElement.NameProperty, title));
            foreach (var (scope, depth) in new[] { (AutomationElement.FromHandle(owner), TreeScope.Descendants), (AutomationElement.RootElement, TreeScope.Children) })
            {
                var windows = scope.FindAll(depth, condition);
                foreach (AutomationElement candidate in windows)
                    if (GetWindow(new IntPtr(candidate.Current.NativeWindowHandle), 4) == owner) { dialog = candidate; break; }
                if (dialog is not null) break;
            }
            if (dialog is null) await Task.Delay(50, token);
        }
        var filenameHost = dialog.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.AutomationIdProperty, "FileNameControlHost"));
        var edit = filenameHost?.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
            ?? dialog.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.AutomationIdProperty, "1152")))
            ?? throw new InvalidOperationException("OwnedDialogFilenameEditMissing");
        ((ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern)).SetValue(path);
        var accept = dialog.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.AutomationIdProperty, "1")))
            ?? throw new InvalidOperationException("OwnedDialogAcceptButtonMissing");
        ((InvokePattern)accept.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
}
