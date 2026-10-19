using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DocView.Application;
using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

/// <summary>Фиксирует переданную конфигурацию поставщика без открытия соединения и изменения параметров.</summary>
public static class SqlConnectionIdentity
{
    public static SqlConnectionObservation Capture(string databaseKey, string? actualConfiguration)
    {
        if (actualConfiguration is null) return new(null, "NotProvided");
        if (actualConfiguration.Length == 0) return new(null, "Unknown", Raw: actualConfiguration);
        try
        {
            var builder = new SqlConnectionStringBuilder(actualConfiguration);
            // Все поддерживаемые действующие исходные и явные значения: псевдонимы, порядок
            // и отсутствующие либо явные исходные значения нормализуются, разные способы подлинности и настройки различаются.
            var canonical = new StringBuilder(databaseKey).Append('\0');
            foreach (string key in builder.Keys.Cast<string>().Order(StringComparer.Ordinal))
            {
                string value = Convert.ToString(builder[key], CultureInfo.InvariantCulture) ?? "";
                canonical.Append(key.Length).Append(':').Append(key).Append(value.Length).Append(':').Append(value);
            }
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));
            return new(new Guid(hash.AsSpan(0, 16)), "Known", builder.DataSource, builder.InitialCatalog, actualConfiguration);
        }
        catch (ArgumentException)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(databaseKey + "\0unknown\0" + actualConfiguration));
            return new(new Guid(hash.AsSpan(0, 16)), "Unknown", Raw: actualConfiguration);
        }
    }
}
