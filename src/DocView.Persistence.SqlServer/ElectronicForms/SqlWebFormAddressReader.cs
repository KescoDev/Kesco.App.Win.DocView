using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Legacy URLsData.GetField(URL, code), using the documents connection and original keys.</summary>
public sealed class SqlWebFormAddressReader(IDatabaseExecutor documents) : IWebFormAddressReader
{
    private readonly Dictionary<WebFormAddressKind, Uri> cached = [];
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<Uri?> ReadAsync(WebFormAddressKind kind, CancellationToken token)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (cached.TryGetValue(kind, out var address)) return address;
            var value = (await documents.QueryAsync<string>("WebForm.Address.Read",
                """
                    SELECT URL
                    FROM dbo.URLs
                    WHERE КодURL = @Id;
                    """, new Dictionary<string, object?> { ["Id"] = (int)kind }, token)
                .ConfigureAwait(false)).SingleOrDefault()?.Trim();
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(value)) return null;
            if (value.Length > 4096 || !Uri.TryCreate(value, UriKind.Absolute, out address) ||
                address.Scheme is not ("http" or "https") || address.UserInfo.Length != 0 || address.Fragment.Length != 0)
                throw new InvalidDataException("Invalid database web form URI.");
            cached.Add(kind, address);
            return address;
        }
        finally { gate.Release(); }
    }
}
