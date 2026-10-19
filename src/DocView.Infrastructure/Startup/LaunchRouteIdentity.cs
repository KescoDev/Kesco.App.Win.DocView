using System.Security.Cryptography;
using System.Text;

namespace DocView.Infrastructure;

/// <summary>Версионированная идентичность продукта без путей установки и отдельных рабочих ключей запуска.</summary>
public static class LaunchRouteIdentity
{
    /// <summary>Искусственное пространство задаётся явно; из демонстрационного префикса не выводится.</summary>
    public static string Create(string ownerSid, int sessionId, Guid? syntheticInvocation = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerSid);
        if (sessionId < 0) throw new ArgumentOutOfRangeException(nameof(sessionId));
        if (syntheticInvocation == Guid.Empty) throw new ArgumentException("SyntheticInvocationInvalid", nameof(syntheticInvocation));
        string scope = syntheticInvocation is { } invocation ? "synthetic:" + invocation.ToString("N") : "production";
        string identity = $"Kesco.DocView|{ownerSid}|{sessionId.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{scope}";
        return "DocView.Launch.v2." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }
}
