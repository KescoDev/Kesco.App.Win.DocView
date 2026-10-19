using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace DocView.Infrastructure;

/// <summary>Прежние правила SMTP: HKCU\Software\Kesco, порт 25, без явных учётных данных и TLS.</summary>
public sealed class LegacyArchiveErrorMailTransport60 : IErrorEmailTransport
{
    private readonly string host;
    private readonly string support;
    private LegacyArchiveErrorMailTransport60(string host, string support) { this.host = host; this.support = support; }

    /// <summary>Фиксирует текущие настройки реестра; отсутствие и неверные значения оставляют устойчивые уведомления ожидающими.</summary>
    public static IErrorEmailTransport? FromRegistry() => FromSettings(LegacyArchiveErrorMailSettings60.Read());

    internal static IErrorEmailTransport? FromSettings(LegacyArchiveErrorMailSettings60 settings)
    {
        string? host = settings.SmtpServer?.Trim(), support = settings.SupportEmail?.Trim();
        if (host is null || host.Length is < 1 or > 253 || Uri.CheckHostName(host) == UriHostNameType.Unknown ||
            support is null || support.Length is < 1 or > 254 || support.Any(char.IsControl) ||
            !MailboxAddress.TryParse(support, out var address) || address.Address != support || !string.IsNullOrEmpty(address.Name)) return null;
        return new LegacyArchiveErrorMailTransport60(host, support);
    }

    /// <inheritdoc />
    public async Task SendAsync(ErrorEmailReport report, CancellationToken token)
    {
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress("DocView", support)); message.To.Add(new MailboxAddress("", support));
        message.Subject = report.Subject;
        message.Body = new TextPart("html") { Text = report.ToHtml(), ContentTransferEncoding = ContentEncoding.Base64 };
        message.Body.ContentType.Charset = Encoding.UTF8.WebName;
        using var client = new SmtpClient { Timeout = 10000 };
        await client.ConnectAsync(host, 25, SecureSocketOptions.None, token).ConfigureAwait(false);
        await client.SendAsync(message, token).ConfigureAwait(false);
        // Подтверждение SendAsync означает успешную доставку. Ошибка отключения не должна создавать неоднозначный повтор.
        try { await client.DisconnectAsync(true, token).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or MailKit.ProtocolException or OperationCanceledException) { }
    }
}
