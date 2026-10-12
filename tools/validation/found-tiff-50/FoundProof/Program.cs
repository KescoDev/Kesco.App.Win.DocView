using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    static object Field(object owner, string name) => owner.GetType().GetField(name, Flags)!.GetValue(owner)!;
    [STAThread] static int Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 1; var checks = new List<string>(); var snapshots = new List<object>();
        app.Startup += async (_, _) =>
        {
            Window? window = null; IDisposable? cursor = null; string? failure = null;
            try
            {
                var reader = new FoundReader(); var search = new SearchResultsViewModel(new(reader, NullLogger<SearchResultsBrowser>.Instance), new SearchXmlAnalyzer(new LegacySearchXmlAdapter()));
                var work = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
                var catalogStore = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
                var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
                var assembly = Assembly.Load("DocView.Presentation.Wpf");
                var cursorType = assembly.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor", true)!;
                cursor = (IDisposable)Activator.CreateInstance(cursorType, Flags, null, [app.Dispatcher], null)!;
                var constructor = assembly.GetType("DocView.Presentation.Wpf.MainWindow", true)!.GetConstructors(Flags).Single();
                var parameters = constructor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
                void Set(string name, object value) => values[Array.FindIndex(parameters, p => p.Name == name)] = value;
                Set("model", work); Set("demo", true); Set("logs", new Lifetime()); Set("logger", NullLogger.Instance);
                bool existingProfile = args.Length > 1 && args[1] == "LegacyProfile";
                if (existingProfile) Set("displayStore", new MemoryDisplayStore());
                Set("catalog", new CatalogViewModel(catalog)); Set("searchResults", search);
                Set("lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, format, multiple) => new(catalog, kind, text, format, multiple)));
                window = (Window)constructor.Invoke(values); window.Show();
                await Wait(() => !(bool)Field(window, "initializingWorkspace"));
                var workspace = (ArchiveWorkspaceViewModel)Field(window, "workspace"); var grid = (DataGrid)Field(window, "documents");
                var workNode = workspace.Folders.OfType<FolderNode>().First();
                int employee = search.Roots.First().EmployeeId;
                async Task Idle() => await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
                object Snapshot(string name) => new { Name = name, Font = grid.FontFamily.Source, grid.FontSize,
                    GridLines = grid.GridLinesVisibility.ToString(), grid.EnableRowVirtualization, grid.EnableColumnVirtualization,
                    Columns = grid.Columns.Select(c => new { c.SortMemberPath, c.DisplayIndex, Width = c.Width.Value, Visible = c.Visibility == Visibility.Visible }),
                    Rows = workspace.Documents.Select(r => new { r.AutomationId, r.IsRead, HasWorkCapability = r.Work is not null }),
                    DpiX = VisualTreeHelper.GetDpi(window).PixelsPerInchX };
                void Capture(string name)
                {
                    window.UpdateLayout(); snapshots.Add(Snapshot(name));
                    var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(window); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(root, name + ".png")); png.Save(file);
                }
                await workspace.SelectAsync(workNode); await Idle(); Capture("Work");
                string font = grid.FontFamily.Source; double fontSize = grid.FontSize;
                reader.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task pending = workspace.ShowFoundAsync(employee); await Wait(() => reader.Admitted);
                Check(Mouse.OverrideCursor == Cursors.Wait, "SlowFoundShowsWaitBeforeProviderCompletion");
                reader.Gate.SetResult(); await pending; await Idle(); Capture("Found");
                Check(DatabaseActivity.ActiveCount == 0 && Mouse.OverrideCursor != Cursors.Wait, "FoundCompletionRestoresCursor");
                Check(ReferenceEquals(grid, Field(window, "documents")) && grid.FontFamily.Source == font && grid.FontSize == fontSize, "FoundSharesActualWorkGridAndFont");
                Check(grid.Columns.OfType<DataGridTextColumn>().All(column => column.ElementStyle?.Setters.OfType<Setter>().Any(setter => setter.Property == TextBlock.TextTrimmingProperty && Equals(setter.Value, TextTrimming.CharacterEllipsis)) == true), "SharedTextEllipsisForNarrowColumns");
                if (existingProfile) Check(grid.Columns.Single(column => column.SortMemberPath == "Title").Width.Value == 120 && grid.Columns.Single(column => column.SortMemberPath == "TypeName").Visibility == Visibility.Collapsed, "ExistingFoundWidthsAndHiddenColumnsPreserved");
                Check(workspace.Documents.All(row => row.Work is null && row.AutomationId.StartsWith("Found.Document.")), "FoundKeepsOwnIdentityAndNoWorkCapability");
                await search.ChildrenAsync(search.Roots.First()); await workspace.SelectAsync(search.Roots.First().Children.First());
                if (search.NeedsConfirmation) await search.ConfirmAsync(); await Idle(); Capture("SavedQuery");
                Check(workspace.ListStyle == DocumentListStyle.SavedQuery && ReferenceEquals(grid, Field(window, "documents")), "SavedQuerySharesGrid");
                await workspace.SelectAsync(workNode); await Idle(); Capture("WorkReturned");
                reader.Empty = true; await workspace.ShowFoundAsync(employee); await Idle(); Capture("EmptyFound");
                Check(workspace.Documents.Count == 0 && DatabaseActivity.ActiveCount == 0 && Mouse.OverrideCursor != Cursors.Wait, "EmptyFoundDrainsWait");
                reader.Empty = false; reader.Throw = true; await workspace.ShowFoundAsync(employee); await Idle();
                Check(DatabaseActivity.ActiveCount == 0 && Mouse.OverrideCursor != Cursors.Wait, "FoundExceptionDrainsWait"); reader.Throw = false;
                reader.Admitted = false; reader.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously); pending = workspace.ShowFoundAsync(employee);
                await Wait(() => reader.Admitted); search.Cancel(); await pending; await Idle();
                Check(DatabaseActivity.ActiveCount == 0 && Mouse.OverrideCursor != Cursors.Wait, "FoundCancelDrainsWait"); reader.Gate = null;
                window.WindowState = WindowState.Normal; window.Width = 760; window.Height = 480;
                await workspace.ShowFoundAsync(employee); await Idle(); Capture("NarrowFound");
                Check(grid.EnableRowVirtualization && grid.EnableColumnVirtualization, "VirtualizationRetained");
                code = 0;
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                window?.Close(); if (window is not null) await Wait(() => !window.IsVisible); cursor?.Dispose();
                File.WriteAllText(Path.Combine(root, "found-proof.json"), JsonSerializer.Serialize(new { Passed = code == 0, Failure = failure,
                    Checks = checks, Snapshots = snapshots, CursorWritesByHarness = 0, ActualMainWindow = true, ControlledReadProvider = true,
                    ActualSql = false, NativeDpi150Verified = false }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(code);
            }
        };
        app.Run(); return code;
    }
    static async Task Wait(Func<bool> condition)
    { var until = DateTime.UtcNow.AddSeconds(30); while (!condition()) { if (DateTime.UtcNow >= until) throw new TimeoutException("Owned GUI probe deadline"); await Task.Delay(30); } }
    sealed class Lifetime : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    sealed class MemoryDisplayStore : IWorkspaceDisplayStore
    {
        WorkspaceDisplayPreferences value = Create();
        static WorkspaceDisplayPreferences Create()
        {
            var found = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Found);
            var columns = found.Columns.Select(column => column.Field == DocumentSortField.Title ? column with { Width = 120 } : column.Field == DocumentSortField.TypeName ? column with { Width = 71, Visible = false } : column).ToArray();
            return new(new(), [found with { Columns = columns }, new(DocumentListStyle.SavedQuery, found.Sort, columns)]);
        }
        public Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(value); }
        public Task WriteAsync(WorkspaceDisplayPreferences preferences, CancellationToken token) { token.ThrowIfCancellationRequested(); value = preferences; return Task.CompletedTask; }
    }
    sealed class FoundReader : ISearchResultsReader
    {
        internal TaskCompletionSource? Gate; internal bool Empty, Throw; internal volatile bool Admitted;
        public async Task<FoundDocumentPage> ReadDocumentsAsync(SearchResultsContext context, DocView.Domain.PageRequest page, CancellationToken token)
        {
            using var scope = await DatabaseActivity.EnterAsync();
            Admitted = true;
            if (Gate is { } gate) await gate.Task.WaitAsync(token);
            if (Throw) throw new IOException("Synthetic read failure");
            return new(Empty ? [] : [new(101, new string('Ж', 150), "Синтетический документ", "001", new(2026, 10, 12)) { IsRead = false },
                new(102, "Прочитанный документ", "Тест", "002", new(2026, 10, 12))], false);
        }
        public Task<DocumentDetails?> ReadDetailsAsync(SearchResultsContext context, int id, CancellationToken token) => Task.FromResult<DocumentDetails?>(null);
        public Task<SavedQueryPage> ReadQueriesAsync(int employee, DocView.Domain.PageRequest page, CancellationToken token) => Task.FromResult(new SavedQueryPage([new(1, "Синтетический запрос")], false));
        public Task<SavedQuerySnapshot?> ReadQueryAsync(int employee, int id, CancellationToken token) => Task.FromResult<SavedQuerySnapshot?>(new(1, "Синтетический запрос", "<Options />"));
    }
}
