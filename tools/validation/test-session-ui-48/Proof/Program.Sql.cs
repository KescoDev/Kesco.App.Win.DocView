using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static async Task<int> SqlAsync(string root)
    {
        string? failure = null; int types = 0, documents = 0, templates = 0;
        var results = new List<object>();
        var addresses = new List<object>();
        try
        {
            using var token = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var database = SqlStandConfiguration.CreateReadOnlyProbeExecutor(NullLogger<SqlDatabaseExecutor>.Instance);
            var addressReader = new SqlWebFormAddressReader(database);
            foreach (var kind in Enum.GetValues<WebFormAddressKind>())
            {
                var uri = await addressReader.ReadAsync(kind, token.Token);
                addresses.Add(new { Kind = kind.ToString(), Key = (int)kind, Present = uri is not null,
                    UriSha256 = uri is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri))) });
            }
            var counts = await database.QueryAsync<TypeCount>("Incident48.FormTypeInventory",
                """
                    SELECT COUNT (*) AS Count
                    FROM dbo.ТипыДокументов
                    WHERE ISNULL (URL, '') <> ''
                    """, new { }, token.Token);
            types = counts.Single().Count;
            var candidates = await database.QueryAsync<FormCandidate>("Incident48.FormDocumentInventory", """
                SELECT TOP (5) d.КодДокумента AS DocumentId
                FROM dbo.vwДокументы d
                INNER
                JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
                WHERE ISNULL (t.URL, '') <> ''
                ORDER BY d.КодДокумента DESC
                """, new { }, token.Token);
            var reader = new SqlDocumentContentReader(database, Environment.MachineName);
            var navigation = new ElectronicFormNavigationService(reader, new ElectronicFormNavigationPolicy(), NullLogger.Instance);
            foreach (var candidate in candidates)
            {
                var context = new DocumentNodeContext(candidate.DocumentId);
                var metadata = await reader.ReadFormAsync(context, candidate.DocumentId, token.Token);
                documents++;
                if (metadata?.HasElectronicData != true) continue;
                var uri = await navigation.ResolveAsync(context, candidate.DocumentId, Guid.Empty, true, false, null, new HashSet<string>(), token.Token);
                templates++;
                results.Add(new { DocumentId = candidate.DocumentId, TypeId = metadata.TypeId, HasImages = metadata.HasImages,
                    OriginSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.GetLeftPart(UriPartial.Authority)))),
                    Scheme = uri.Scheme, Engine = BrowserCompatibilityConfiguration.Parse(null, new HashSet<string>()).EngineForDocument(uri).ToString() });
            }
        }
        catch (Exception error) { failure = error is DatabaseFailureException sql ? sql.Kind.ToString() : error.GetType().Name; }
        File.WriteAllText(Path.Combine(root, "sql.json"), JsonSerializer.Serialize(new { Success = failure is null, FailureCode = failure,
            TypesWithUrls = types, AuthorizedDocumentsRead = documents, ResolvedElectronicForms = templates, Documents = results, DatabaseAddresses = addresses,
            ReadOnly = true, ProductionWrites = false, EndpointNavigation = false, ActualRegistryConnection = true }));
        // Missing external DB is a recorded gate, not a harness crash or fabricated PASS.
        return 0;
    }
    private sealed record TypeCount(int Count);
    private sealed record FormCandidate(int DocumentId);
}
