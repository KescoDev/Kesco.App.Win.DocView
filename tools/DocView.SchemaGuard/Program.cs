using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.SqlServer.Management.Smo;

namespace DocView.SchemaGuard;

/// <summary>Build-time table-column composition check; full original-schema comparison is an explicit separate command.</summary>
/// <remarks>
/// Uses Windows authentication to localhost only. Normal builds read table/column names with 2/3 second deadlines.
/// Only --full calls SMO ScriptTransfer (5/30 second deadlines), never TransferData or schema-changing APIs.
/// Owns/disconnects each connection; MSBuild bounds the normal process.
/// Failures never regenerate the expected snapshot or repair the database. Security principals/permissions were
/// excluded from the import contract; row data, current identity values and physical database files are not schema DDL.
/// </remarks>
internal static class Program
{
    private static readonly Source[] Sources =
    [
        new("Документы", "01-Документы.schema.sql", "B92522DEFDAC007A78E6BFD02402AD668654D23030FDDF987633435AC7A7E6F9", 100),
        new("Справочники", "02-Справочники.schema.sql", "100E11F669BDB1A6FBBCA09B46FED379BD8B43D2C3935ECADAFA37DBC641ADDA", 100),
        new("Инвентаризация", "03-Инвентаризация.schema.sql", "CC24A99C92F658E74D2C54F95FC4A4B2999EAFD9D5DF43BE517FEB7CC082753B", 130)
    ];

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--full") return RunFull();
            if (args.Length == 2 && args[0] == "--export-columns-from-snapshots") return ExportColumns(args[1]);
            if (args.Length == 2 && args[0] == "--verify-and-export-fingerprint")
            {
                if (File.Exists(args[1])) throw new IOException("Refusing to overwrite a fingerprint.");
                var before = MetadataFingerprint.Read();
                if (RunFull() != 0) return 1;
                var after = MetadataFingerprint.Read();
                if (MetadataFingerprint.Compare(before, after).Count != 0) throw new InvalidDataException("Schema changed during verification.");
                using var file = new FileStream(args[1], FileMode.CreateNew, FileAccess.Write);
                JsonSerializer.Serialize(file, after, new JsonSerializerOptions { WriteIndented = true });
                Console.WriteLine("INFO: Full verification passed; new fingerprint exported for review. Existing baseline was not replaced.");
                return 0;
            }
            if (args.Length != 0) throw new ArgumentException("Unsupported schema guard command.");
            var watch = Stopwatch.StartNew();
            Console.WriteLine("INFO: Checking table-column names/order only; full DDL comparison is not running.");
            var expected = JsonSerializer.Deserialize<TableColumnSet[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Baseline", "original-table-columns.json")))
                ?? throw new InvalidDataException("Original column baseline is missing.");
            var actual = TableColumns.Read();
            var differences = TableColumns.Compare(expected, actual);
            foreach (var difference in differences) Console.Error.WriteLine("SCHEMA005: table columns changed: " + difference);
            Console.WriteLine($"INFO: Table-column self-test {(differences.Count == 0 ? "PASS" : "FAIL")}; {watch.ElapsedMilliseconds} ms; 3 databases; {actual.Count} tables; names/order only; read-only.");
            return differences.Count == 0 ? 0 : 1;
        }
        catch (Exception error)
        {
            if (error is Microsoft.Data.SqlClient.SqlException sql)
                Console.Error.WriteLine($"SCHEMA006: SQL diagnostic number={sql.Number}, state={sql.State}, class={sql.Class}; no query/connection values logged.");
            Console.Error.WriteLine($"SCHEMA004: comparison incomplete ({error.GetType().Name}). Check the original column baseline and localhost Windows SQL access. Full DDL comparison is a separate command.");
            return 1;
        }
    }

    /// <summary>One-off offline derivation from hash-pinned originals, never from the current database.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int ExportColumns(string path)
    {
        if (File.Exists(path)) throw new IOException("Refusing to overwrite column baseline.");
        string directory = Environment.GetEnvironmentVariable("DOCVIEW_SCHEMA_DIR")
            ?? @"C:\Users\Nick\Documents\DocView-Database-Schema-Tools_Token\DbSchemas";
        var tables = Sources.SelectMany(source =>
        {
            using var stream = new MemoryStream(VerifySource(directory, source));
            using var reader = new StreamReader(stream);
            return SnapshotColumns.Read(source.Name, reader.ReadToEnd());
        }).ToArray();
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(file, tables, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Console.WriteLine($"INFO: Extracted {tables.Length} original table definitions offline; no database connection.");
        return 0;
    }

    /// <summary>Optional exhaustive SMO/ScriptDOM check, kept outside the fast build path and its JIT dependency graph.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int RunFull()
    {
        try
        {
            var watch = Stopwatch.StartNew();
            string directory = Environment.GetEnvironmentVariable("DOCVIEW_SCHEMA_DIR")
                ?? @"C:\Users\Nick\Documents\DocView-Database-Schema-Tools_Token\DbSchemas";
            var omissions = JsonSerializer.Deserialize<Omission[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Baseline", "approved-omissions.json")))
                ?? throw new InvalidDataException("Missing omissions policy.");
            if (omissions.Length != 84) throw new InvalidDataException("Unexpected omissions policy.");
            // Verify all original bytes before SQL; no mutable external manifest can repin these hashes.
            var expected = Sources.ToDictionary(s => s.Name, s => ReadExpected(directory, s, omissions));
            var server = new Server("localhost");
            server.ConnectionContext.LoginSecure = true;
            server.ConnectionContext.ConnectTimeout = 5;
            server.ConnectionContext.StatementTimeout = 30;
            server.ConnectionContext.TrustServerCertificate = true;
            bool matches = true;
            try
            {
                foreach (var source in Sources)
                {
                    var database = server.Databases[source.Name];
                    if (database is null) { Console.Error.WriteLine($"SCHEMA001: database unavailable: {source.Name}"); matches = false; continue; }
                    if (database.Collation != "Cyrillic_General_CI_AS" || (int)database.CompatibilityLevel != source.Compatibility)
                    { Console.Error.WriteLine($"SCHEMA002: database options changed: {source.Name}"); matches = false; }
                    var transfer = new Transfer(database) { CopyAllObjects = true, CopySchema = true, CopyData = false, CopyAllUsers = false, CopyAllRoles = false };
                    transfer.Options = new ScriptingOptions { WithDependencies = true, ContinueScriptingOnError = false,
                        ScriptDrops = false, IncludeHeaders = false, SchemaQualify = true, DriAll = true, Indexes = true,
                        Triggers = true, ExtendedProperties = true, FullTextIndexes = true, Permissions = false,
                        IncludeDatabaseContext = false, ScriptBatchTerminator = true };
                    // ScriptTransfer returns one batch per string. ScriptBatchTerminator adds GO only for file output.
                    string live = string.Join("\nGO\n", transfer.ScriptTransfer().Cast<string>()) + "\nGO\n";
                    var actual = SchemaScript.Read(live).Where(x => !SchemaComparison.IsSecurityPrincipal(x)).ToArray();
                    var differences = SchemaComparison.Compare(expected[source.Name], actual);
                    foreach (string difference in differences.Take(12)) Console.Error.WriteLine($"SCHEMA003: {source.Name}: {difference}");
                    if (differences.Count != 0) matches = false;
                    Console.WriteLine($"INFO: Schema self-test {source.Name}: expected={expected[source.Name].Count}, actual={actual.Length}, differences={differences.Count}");
                }
            }
            finally { server.ConnectionContext.Disconnect(); }
            Console.WriteLine($"INFO: Schema self-test {(matches ? "PASS" : "FAIL")}; {watch.ElapsedMilliseconds} ms; read-only.");
            return matches ? 0 : 1;
        }
        catch (Exception error)
        {
            // Driver/SMO messages may include SQL/configuration; diagnostics expose only a safe type.
            Console.Error.WriteLine($"SCHEMA004: comparison incomplete ({error.GetType().Name}). Check original export, baseline policy and localhost Windows SQL access.");
            return 1;
        }
    }

    private static IReadOnlyList<SchemaBatch> ReadExpected(string directory, Source source, Omission[] omissions)
    {
        byte[] bytes = VerifySource(directory, source);
        using var stream = new MemoryStream(bytes); using var reader = new StreamReader(stream);
        var batches = SchemaScript.Read(reader.ReadToEnd());
        var skipped = omissions.Where(o => o.Database == source.Name).ToArray();
        if (skipped.Select(x => x.Line).Distinct().Count() != skipped.Length) throw new InvalidDataException("Duplicate omission.");
        foreach (var omission in skipped)
            if (!batches.Any(b => b.Line == omission.Line && b.Hash == omission.Hash)) throw new InvalidDataException("Omission no longer matches original batch.");
        return batches.Where(b => !skipped.Any(o => o.Line == b.Line) && !SchemaComparison.IsSecurityPrincipal(b)).ToArray();
    }

    private static byte[] VerifySource(string directory, Source source)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(directory, source.File));
        if (Convert.ToHexString(SHA256.HashData(bytes)) != source.Hash) throw new InvalidDataException("Original export checksum differs.");
        return bytes;
    }

    private sealed record Source(string Name, string File, string Hash, int Compatibility);
    private sealed record Omission(string Database, int Line, string Hash, string Label);
}
