using System.Collections.Immutable;
using System.Net;
using System.Net.Mail;

namespace DocView.Infrastructure;

/// <summary>Доверенная область EWS единственного оператора из сборки зависимостей; не заполняется из тел сообщений и межпроцессных URL.</summary>
/// <remarks>Folder IDs must be the actual authorized mailbox folders, including Sent Items. Sender choices
/// are already authorized identities; this adapter never changes an account's primary SMTP address.</remarks>
public sealed record EwsMailboxOptions(Uri Endpoint, int ActorId, string Mailbox,
    string SentFolderId, ImmutableArray<string> FolderIds, ImmutableArray<string> SenderAddresses,
    string ServerVersion = "Exchange2010_SP1", bool AllowResponses = false)
{
    /// <summary>Отклоняет чрезмерные идентификаторы, перенаправления в конфигурации и неподдерживаемые версии протокола.</summary>
    public void Validate()
    {
        if (Endpoint is null || !Endpoint.IsAbsoluteUri || Endpoint.Scheme != Uri.UriSchemeHttps ||
            Endpoint.UserInfo.Length != 0 || Endpoint.Fragment.Length != 0 || Endpoint.Query.Length != 0 ||
            ActorId <= 0 || !Address(Mailbox) || !Id(SentFolderId) || FolderIds.IsDefaultOrEmpty || FolderIds.Length > 128 ||
            FolderIds.Any(x => !Id(x)) || FolderIds.Distinct(StringComparer.Ordinal).Count() != FolderIds.Length ||
            !FolderIds.Contains(SentFolderId) || SenderAddresses.IsDefaultOrEmpty || SenderAddresses.Length > 100 ||
            SenderAddresses.Any(x => !Address(x)) ||
            ServerVersion is not ("Exchange2010_SP1" or "Exchange2013"))
            throw new ArgumentException("An explicit authorized EWS scope is required.");
    }

    internal static bool Id(string? value) => value is { Length: > 0 and <= 2048 } && !value.Any(char.IsControl);
    private static bool Address(string? value) => value is { Length: > 0 and <= 320 } &&
        !value.Any(char.IsControl) && MailAddress.TryCreate(value, out var address) &&
        address.Address.Equals(value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Создаёт исключительного клиента с аутентификацией Windows без перенаправлений, cookie и промежуточных обработчиков повтора.</summary>
    /// <remarks>Composition owns disposal after all feature owners drain. No certificate bypass or embedded credentials.</remarks>
    public static HttpClient CreateWindowsClient() => new(new HttpClientHandler
    {
        UseDefaultCredentials = true,
        PreAuthenticate = true,
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
        MaxConnectionsPerServer = 3
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    /// <inheritdoc />
    public override string ToString() => nameof(EwsMailboxOptions);
}
