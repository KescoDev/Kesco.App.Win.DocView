using MailKit.Net.Smtp;
using MimeKit;

namespace DocView.Infrastructure;

/// <summary>Asynchronous notification delivery port; simulators never contact a production mailbox.</summary>
public interface IErrorEmailTransport
{
    /// <summary>Sends one bounded report with cancellation/deadline. A failed acknowledgement must not cause automatic retries.</summary>
    Task SendAsync(ErrorEmailReport report, CancellationToken token);
}

/// <summary>Standard MailKit SMTP/TLS adapter for explicitly configured production diagnostics.</summary>
/// <remarks>Called only by the common engine's single email consumer. Owns/disposes one client/message per attempt;
/// genuine async connect/auth/send/disconnect, required TLS/default certificate validation and ten-second transport
/// timeout. The queue supplies its deadline token. Credentials are read from DOCVIEW_ERROR_MAIL_USER/PASSWORD;
/// no protocol logger, certificate bypass, document attachment, hidden retry or UI-thread SMTP call.</remarks>
public sealed class SmtpErrorEmailTransport(ProductionErrorMailOptions options) : IErrorEmailTransport
{
    /// <inheritdoc />
    public async Task SendAsync(ErrorEmailReport report, CancellationToken token)
    {
        using var message = new MimeMessage(); message.From.Add(MailboxAddress.Parse(options.From));
        foreach (string recipient in options.To) message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = report.Subject;
        message.Body = new TextPart("html") { Text = report.ToHtml() };
        using var client = new SmtpClient { Timeout = 10000 };
        await client.ConnectAsync(options.Host, options.Port, options.Security, token).ConfigureAwait(false);
        string? user = options.EnvironmentValue("DOCVIEW_ERROR_MAIL_USER"), password = options.EnvironmentValue("DOCVIEW_ERROR_MAIL_PASSWORD");
        if (!string.IsNullOrEmpty(user) || !string.IsNullOrEmpty(password))
        {
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password) || user.Length > 256 || password.Length > 4096)
                throw new InvalidOperationException("Incomplete SMTP credential configuration.");
            await client.AuthenticateAsync(user, password, token).ConfigureAwait(false);
        }
        await client.SendAsync(message, token).ConfigureAwait(false);
        await client.DisconnectAsync(true, token).ConfigureAwait(false);
    }
}
