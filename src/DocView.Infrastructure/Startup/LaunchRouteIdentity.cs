using System.Security.Cryptography;
using System.Text;

namespace DocView.Infrastructure;

/// <summary>Versioned product identity, without installation paths or per-launch production keys.</summary>
public static class LaunchRouteIdentity
{
    /// <summary>A synthetic namespace must be explicitly supplied; it never follows from a demo prefix.</summary>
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
