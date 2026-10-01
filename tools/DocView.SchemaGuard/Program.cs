using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;


namespace DocView.SchemaGuard;

/// <summary>Build-time table-column composition check; full schema comparison has been removed by user decision.</summary>
/// <remarks>
/// Uses Windows authentication to localhost only. Normal builds read table/column names with 2/3 second deadlines.
/// Former full-comparison commands fail before SQL access. No SMO, full-catalog fingerprints or DDL comparison remain.
/// Owns/disconnects each connection; MSBuild bounds the normal process.
/// Failures never regenerate the expected snapshot or repair the database. Security principals/permissions are
/// outside the column-only contract, as are types, indexes, constraints, procedures and triggers.
/// </remarks>
internal static class Program
{
    private static readonly Source[] Sources =
    [
        new("Документы", "01-Документы.schema.sql", "B92522DEFDAC007A78E6BFD02402AD668654D23030FDDF987633435AC7A7E6F9"),
        new("Справочники", "02-Справочники.schema.sql", "100E11F669BDB1A6FBBCA09B46FED379BD8B43D2C3935ECADAFA37DBC641ADDA"),
        new("Инвентаризация", "03-Инвентаризация.schema.sql", "CC24A99C92F658E74D2C54F95FC4A4B2999EAFD9D5DF43BE517FEB7CC082753B")
    ];

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0] is "--full" or "--verify-and-export-fingerprint")
            { Console.Error.WriteLine("SCHEMA007: Full schema verification is disabled by project policy; use the column-only check without arguments."); return 2; }
            if (args.Length == 2 && args[0] == "--export-columns-from-snapshots") return ExportColumns(args[1]);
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
            Console.Error.WriteLine($"SCHEMA004: comparison incomplete ({error.GetType().Name}). Check the original column baseline and localhost Windows SQL access. Full DDL comparison is disabled.");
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

    private static byte[] VerifySource(string directory, Source source)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(directory, source.File));
        if (Convert.ToHexString(SHA256.HashData(bytes)) != source.Hash) throw new InvalidDataException("Original export checksum differs.");
        return bytes;
    }

    private sealed record Source(string Name, string File, string Hash);
}
