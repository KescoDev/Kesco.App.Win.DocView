using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;

internal static partial class Program
{
    private static int NonFaxStandRoot(string[] args)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var fixture = new ReadOnlyStandFixture(); var captures = new List<object>();
        string? failure = null; Window? window = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                while (!File.Exists(args[0])) await Task.Delay(20, deadline.Token);
                var options = DocViewLoggingOptions.Load(Path.Combine(args[1], "absent.json"), _ => null) with
                { Directory = Path.Combine(args[1], "Logs") };
                await using var sink = new JsonFileLoggerProvider(options);
                using var logging = DocViewLoggingComposition.CreateFactory(sink);
                var type = typeof(DocView.Presentation.Wpf.StartupSplashPresenter).Assembly.GetType("DocView.Presentation.Wpf.DocumentSaveStandWindow", true)!;
                window = (Window)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                    [false, sink, logging, false, fixture], null)!;
                var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                window.Closed += (_, _) => closed.TrySetResult();
                window.Show(); await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Capture("normal");
                window.WindowState = WindowState.Normal; window.Width = window.MinWidth; window.Height = window.MinHeight;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); Capture("minimum");
                if (fixture.InitializeCalls != 0 || fixture.FaxCalls != 0 || fixture.WriteCalls != 0)
                    throw new InvalidOperationException("RootOpeningInvokedFixtureOrFaxEffects");
                window.Close(); await closed.Task.WaitAsync(deadline.Token);
                if (fixture.Disposals != 1 || fixture.ShutdownReviews != 1)
                    throw new InvalidOperationException("FixtureCloseWasNotOwnedAndDrained");
                window = null;

                void Capture(string size)
                {
                    window!.UpdateLayout();
                    if (GetDpiForWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle) != 96)
                        throw new InvalidOperationException("NativeDpiUnavailable96");
                    var buttons = Descendants(window).OfType<Button>().ToArray();
                    if (buttons.Any(button => AutomationProperties.GetAutomationId(button) is "Save.Stand.OpenFax" or "Save.Stand.SaveFax"))
                        throw new InvalidOperationException("NonFaxFixtureComposedFaxActions");
                    var render = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    render.Render(window); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(render));
                    string path = Path.Combine(args[1], "non-fax-stand-" + size + ".png");
                    using (var stream = File.Create(path)) png.Save(stream);
                    captures.Add(new { Size = size, Width = window.ActualWidth, Height = window.ActualHeight, NativeDpi = 96,
                        Image = Path.GetFileName(path), ImageSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                        Actions = buttons.Select(button => new { Id = AutomationProperties.GetAutomationId(button), Caption = button.Content?.ToString(), button.IsEnabled }).ToArray() });
                }
            }
            catch (Exception error) { failure = error is InvalidOperationException ? error.Message : error.GetType().Name; }
            finally { window?.Close(); app.Shutdown(); }
        };
        app.Run();
        File.WriteAllText(Path.Combine(args[1], "non-fax-stand-root.json"), JsonSerializer.Serialize(new
        {
            Success = failure is null, Failure = failure, Captures = captures,
            fixture.InitializeCalls, fixture.FaxCalls, fixture.WriteCalls, fixture.ShutdownReviews, fixture.Disposals,
            ActualCompiledRoot = true, RecordingFixture = true, SharedSaveGuiConstructed = false,
            LoadedAssemblies = AppDomain.CurrentDomain.GetAssemblies().Where(assembly => assembly.GetName().Name?.StartsWith("DocView.", StringComparison.Ordinal) == true && !assembly.IsDynamic)
                .Select(assembly => new { Name = assembly.GetName().Name, Sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))) }).ToArray()
        }));
        return failure is null ? 0 : 1;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach (object child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject dependency)
                foreach (var descendant in Descendants(dependency)) yield return descendant;
    }

    private sealed class ReadOnlyStandFixture : IDocumentSaveStandInteraction
    {
        internal int InitializeCalls, FaxCalls, WriteCalls, ShutdownReviews, Disposals;
        public bool CanSaveFax => false;
        public bool IsAvailable => false;
        public event EventHandler? Changed { add { } remove { } }
        public Task InitializeAsync(CancellationToken token) { InitializeCalls++; throw new InvalidOperationException("ReadOnlyFixture"); }
        public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token) { WriteCalls++; throw new InvalidOperationException("ReadOnlyFixture"); }
        public Task<bool> OpenFaxAsync(CancellationToken token) { FaxCalls++; throw new InvalidOperationException("FaxPaused"); }
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) { FaxCalls++; throw new InvalidOperationException("FaxPaused"); }
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token) { ShutdownReviews++; return Task.FromResult(new EditingHostDecision(true)); }
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }
}
