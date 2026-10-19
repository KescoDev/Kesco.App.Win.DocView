using Microsoft.Extensions.Compliance.Classification;

namespace DocView.Application;

/// <summary>Portable diagnostic taxonomy used by typed logging contracts, independent of sinks and UI.</summary>
/// <remarks>Secrets and personal values normally stay out of events. If an existing workflow must pass a
/// classified parameter, the common production composition erases it before provider publication. Unknown
/// classification also erases by default; no Debug exception or reversible pseudonymization is configured.</remarks>
public static class DocViewLogClassifications
{
    /// <summary>Credentials, authentication capabilities, connection strings and document/message contents.</summary>
    public static DataClassification Confidential { get; } = new("DocView", nameof(Confidential));
    /// <summary>Unnecessary person names, contact details and other identifying values.</summary>
    public static DataClassification Personal { get; } = new("DocView", nameof(Personal));
}

/// <summary>Marks a typed diagnostic parameter as confidential regardless of its name.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.ReturnValue)]
public sealed class ConfidentialLogDataAttribute() : DataClassificationAttribute(DocViewLogClassifications.Confidential);

/// <summary>Marks a typed diagnostic parameter as personal regardless of its name.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.ReturnValue)]
public sealed class PersonalLogDataAttribute() : DataClassificationAttribute(DocViewLogClassifications.Personal);
