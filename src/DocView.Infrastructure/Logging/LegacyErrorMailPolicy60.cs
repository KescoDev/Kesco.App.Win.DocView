using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Явное намерение почты перенесённых исполнителей DetailedException/LogicalException.</summary>
public interface ILegacyErrorMailIntent60
{
    /// <summary>Признак добавления этим исключением разрешения почты цепочке его оболочек.</summary>
    bool SendMail { get; }
    /// <summary>ExternalError/Alarm требует непустой домен рабочего места, как прежний LogModule приложения.</summary>
    bool ExternalOrAlarm { get; }
}

/// <summary>Допустимость Kesco.Log; исходные сообщения и объекты исключений не сериализует.</summary>
internal static class LegacyErrorMailPolicy60
{
    private static readonly int[] ExternalSql = [-2,-1,2,51,53,64,233,10054,10060,10061,11001,17806,17142,17147,17148,17809,18452,18456,1385,4064,7411,229,8645,1205,6005,9002];
    internal static bool DomainPresent()
    {
        try { return !string.IsNullOrEmpty(IPGlobalProperties.GetIPGlobalProperties().DomainName); }
        catch (NetworkInformationException) { return false; }
    }

    internal static bool Allows(LogLevel level, EventId eventId, SafeLogState state, Exception? error, bool domainPresent)
    {
        if (level is not (LogLevel.Error or LogLevel.Critical)) return false;
        // Общая публикация SQL не имеет объекта исключения; сохраняем исходное исключение по серьёзности.
        if (eventId.Name == "SqlDiagnostic" && state.Any(x => x.Key == "Severity" && x.Value is byte or int && Convert.ToInt32(x.Value) == 12)) return false;
        bool send = error is null, external = false;
        Exception? deepest = null;
        for (int depth = 0; error is not null && depth < 256; depth++, error = error.InnerException)
        {
            deepest = error;
            if (error is ILegacyErrorMailIntent60 intent) { send |= intent.SendMail; external |= intent.ExternalOrAlarm; }
            else if (LegacyType(error, "Kesco.Lib.Log.DetailedException") is { } detailed)
            {
                send |= Read(detailed, error, "SendMail") is true;
                external |= Convert.ToInt32(Read(detailed, error, "PriorityLevel") ?? 1) is 2 or 4;
            }
            else if (LegacyType(error, "Kesco.Lib.Log.LogicalException") is { } logical)
            {
                send = true;
                external |= Convert.ToInt32(Read(logical, error, "PriorityLevel") ?? 1) is 2 or 4;
            }
            else if (IsSql(error)) send |= Convert.ToInt32(Read(error.GetType(), error, "Class") ?? 0) != 12;
            else send = true;
        }
        if (!send) return false;
        if (deepest is not null) external |= IsExternal(deepest);
        if (eventId.Name == "SqlDiagnostic")
            external |= state.Any(x => x.Key == "Number" && x.Value is int number && ExternalSql.Contains(number)) ||
                        state.Any(x => x.Key == "FailureKind" && x.Value?.ToString() is "Connection" or "Timeout");
        return domainPresent || !external;
    }

    private static Type? LegacyType(Exception error, string name)
    {
        for (var type = error.GetType(); type is not null; type = type.BaseType) if (type.FullName == name) return type;
        return null;
    }
    private static bool IsSql(Exception error) => error.GetType().FullName is "Microsoft.Data.SqlClient.SqlException" or "System.Data.SqlClient.SqlException";
    private static object? Read(Type type, Exception error, string property) => type.GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(error);
    private static bool IsExternal(Exception error)
    {
        if (error is FileNotFoundException or DirectoryNotFoundException) return true;
        if (error.HResult is unchecked((int)0x80131515) or unchecked((int)0x80070005) or unchecked((int)0x80131505) or unchecked((int)0x8007203A) or unchecked((int)0x800704D0)) return true;
        if (IsSql(error) && (ExternalSql.Contains(Convert.ToInt32(Read(error.GetType(), error, "Number") ?? 0)) ||
            error.StackTrace?.Contains("SqlConnection.Open", StringComparison.Ordinal) == true || error.StackTrace?.Contains("Connection.OnError", StringComparison.Ordinal) == true)) return true;
        if (error is SocketException socket && socket.ErrorCode is 10054 or 11001 or 10061 or 10065 or 10060) return true;
        if (error is WebException web && (web.Status is not (WebExceptionStatus.ProtocolError or WebExceptionStatus.UnknownError) || web.Response is HttpWebResponse { StatusCode: >= HttpStatusCode.InternalServerError })) return true;
        string[] messages = ["provider: Named Pipes Provider, error: 40", "provider: Поставщик именованных каналов, error: 40", "Не обнаружен ключ защиты программы", "Ошибка настройки маршрутизатора", "Линия CTS не готова к приёму данных", "provider: Shared Memory Provider", "The trust relationship between this workstation and the primary domain failed"];
        return messages.Any(value => error.Message.Contains(value, StringComparison.Ordinal));
    }
}
