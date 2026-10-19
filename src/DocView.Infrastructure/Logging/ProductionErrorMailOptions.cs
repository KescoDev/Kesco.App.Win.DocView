using MailKit.Security;
using MimeKit;

namespace DocView.Infrastructure;

/// <summary>Явные правила уведомлений об ошибках SMTP только рабочей среды; учётные данные не хранятся в JSON и диагностике.</summary>
/// <remarks>Loaded by common logging composition. Disabled/incomplete configuration never connects to a server.
/// Sender/recipients are operator configuration, not values proposed by a document or web page.</remarks>
public sealed class ProductionErrorMailOptions
{
    internal string Host{get;}
    internal int Port{get;}
    internal SecureSocketOptions Security{get;}
    internal string From{get;}
    internal IReadOnlyList<string> To{get;}
    internal Func<string,string?> EnvironmentValue{get;}
    private ProductionErrorMailOptions(ErrorMailSettings settings,Func<string,string?> environment)
    {Host=settings.Host;Port=settings.Port;Security=Enum.Parse<SecureSocketOptions>(settings.Security);From=settings.From;
        To=settings.To.ToArray();EnvironmentValue=environment;}
    internal static ProductionErrorMailOptions? Resolve(ErrorMailSettings? settings,Func<string,string?> environment,out string? issue)
    {
        issue=null;if(settings?.Enabled!=true)return null;
        if(!string.Equals(environment("DOCVIEW_ENVIRONMENT"),"Production",StringComparison.OrdinalIgnoreCase))return null;
        if(settings.Host is null||settings.Host.Length is <1 or >253||Uri.CheckHostName(settings.Host)==UriHostNameType.Unknown||settings.Port is <1 or >65535||
            settings.Security is not ("StartTls" or "SslOnConnect")||settings.To is null||settings.To.Length is <1 or >5||
            !Address(settings.From)||settings.To.Any(x=>!Address(x)))
        {issue="ProductionErrorMailConfigurationInvalid";return null;}
        return new(settings,environment);
    }
    private static bool Address(string? value)=>value is not null&&value.Length is >0 and <=254&&!value.Any(char.IsControl)&&
        MailboxAddress.TryParse(value,out var address)&&string.IsNullOrEmpty(address.Name)&&address.Address==value;
    /// <summary>Безопасное диагностическое представление без сервера, почтовых ящиков и учётных данных.</summary>
    public override string ToString()=>"ProductionErrorMailOptions(TLS enabled)";
}

/// <summary>Несекретные настройки JSON; учётные данные читает только адаптер SMTP из явных переменных окружения.</summary>
internal sealed record ErrorMailSettings
{
    public bool Enabled{get;init;}
    public string Host{get;init;}="";
    public int Port{get;init;}=587;
    public string Security{get;init;}="StartTls";
    public string From{get;init;}="";
    public string[] To{get;init;}=[];
}
