using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Composition root: injects the archive adapter, diagnostics and state; performs no SQL execution.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool demo = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        var sink = new JsonFileLoggerProvider(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "Logs"));
        using var logging = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(sink));
        IArchiveReader reader = demo ? new SimulatedArchiveReader()
            : new SqlArchiveReader(SqlStandConfiguration.CreateExecutor(logging.CreateLogger<SqlDatabaseExecutor>()));
        var model = new ArchiveViewModel(new ArchiveBrowser(reader, logging.CreateLogger<ArchiveBrowser>()));
        return new System.Windows.Application().Run(new MainWindow(model, demo, sink, logging.CreateLogger<MainWindow>()));
    }
}
