using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Safe boundary for historical readback/export as well as current producer snapshots.</summary>
public static class ManagementSafeExport
{
    /// <summary>Historical logs are untrusted; credentials and content fields never acquire export permission.</summary>
    public static ManagementEvent Protect(ManagementEvent value)
    {
        bool hasProtectedProjection = value.ProtectedProjection is not null;
        if (value.ProtectedProjection is { } projection) value = projection with { ProtectedProjection = null };
        string[] denied = ["password", "passwd", "pwd", "secret", "token", "cookie", "authorization", "connectionstring", "credential", "capability", "body", "content", "pixels", "parameter", "xml"];
        var fields = value.Properties.Take(64).ToDictionary(x => DiagnosticText.Protect(x.Key),
            x => denied.Any(name => x.Key.Contains(name, StringComparison.OrdinalIgnoreCase))
                || !hasProtectedProjection && x.Key is "SafeCommand" or "ConnectionServer" or "ConnectionDatabase" or "DiagnosticReason"
                ? "[REDACTED]" : DiagnosticText.Protect(x.Value));
        return value with { Component = DiagnosticText.Protect(value.Component), Operation = DiagnosticText.Protect(value.Operation),
            Message = DiagnosticText.Protect(value.Message), Properties = fields };
    }
}
