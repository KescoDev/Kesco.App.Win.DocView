using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DocView.Application;
using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

/// <summary>Captures supplied provider configuration without opening a connection or changing its options.</summary>
public static class SqlConnectionIdentity
{
    public static SqlConnectionObservation Capture(string databaseKey, string? actualConfiguration)
    {
        if (actualConfiguration is null) return new(null, "NotProvided");
        if (actualConfiguration.Length == 0) return new(null, "Unknown", Raw: actualConfiguration);
        try
        {
            var builder = new SqlConnectionStringBuilder(actualConfiguration);
            // All supported effective defaults as well as explicit values: aliases/order and
            // absent-vs-explicit defaults normalize, different auth/options remain distinct.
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
