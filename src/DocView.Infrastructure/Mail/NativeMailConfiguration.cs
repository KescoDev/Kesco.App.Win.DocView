using System.Collections.Immutable;
using DocView.Domain;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Явная область прежнего EWS, заданная оператором; значения не попадают в исключения и журналы, папки ящика не угадываются.</summary>
public static class NativeMailConfiguration
{
    /// <summary>Отключено без явного включения. Неверная или неполная включённая конфигурация вызывает отказ без сетевого доступа.</summary>
    /// <remarks>Only configuration, not permission discovery. Endpoint is HTTPS; identifiers must be actual authorized
    /// folder IDs. Pipe separates the bounded folder/sender lists; Windows credentials and TLS remain platform-owned.</remarks>
    public static EwsMailboxOptions? Read(Func<string, string?> read, int actor)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (read("DOCVIEW_EWS_ENABLED") != "1") return null;
        try
        {
            var options = new EwsMailboxOptions(new Uri(read("DOCVIEW_EWS_ENDPOINT") ?? "", UriKind.Absolute), actor,
                read("DOCVIEW_EWS_MAILBOX") ?? "", read("DOCVIEW_EWS_SENT_FOLDER_ID") ?? "",
                List(read("DOCVIEW_EWS_FOLDER_IDS")), List(read("DOCVIEW_EWS_SENDERS")),
                read("DOCVIEW_EWS_SERVER_VERSION") ?? "Exchange2010_SP1", read("DOCVIEW_EWS_RESPONSES_ENABLED") == "1");
            options.Validate(); return options;
        }
        catch (Exception error) when (error is ArgumentException or UriFormatException)
        { throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
    }
    private static ImmutableArray<string> List(string? value)
    {
        if (value is null || value.Length > 256 * 1024) throw new ArgumentException("Invalid native EWS scope.");
        return [.. value.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }
}
