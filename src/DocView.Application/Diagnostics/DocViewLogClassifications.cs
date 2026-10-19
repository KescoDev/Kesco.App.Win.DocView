using Microsoft.Extensions.Compliance.Classification;

namespace DocView.Application;

/// <summary>Переносимая классификация диагностики для типизированных контрактов журналирования, независимая от приёмников и интерфейса.</summary>
/// <remarks>Secrets and personal values normally stay out of events. If an existing workflow must pass a
/// classified parameter, the common production composition erases it before provider publication. Unknown
/// classification also erases by default; no Debug exception or reversible pseudonymization is configured.</remarks>
public static class DocViewLogClassifications
{
    /// <summary>Учётные данные, средства аутентификации, строки соединения и содержимое документов или сообщений.</summary>
    public static DataClassification Confidential { get; } = new("DocView", nameof(Confidential));
    /// <summary>Необязательные имена людей, контактные сведения и другие идентифицирующие значения.</summary>
    public static DataClassification Personal { get; } = new("DocView", nameof(Personal));
}

/// <summary>Помечает типизированный диагностический параметр как конфиденциальный независимо от его имени.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.ReturnValue)]
public sealed class ConfidentialLogDataAttribute() : DataClassificationAttribute(DocViewLogClassifications.Confidential);

/// <summary>Помечает типизированный диагностический параметр как персональный независимо от его имени.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.ReturnValue)]
public sealed class PersonalLogDataAttribute() : DataClassificationAttribute(DocViewLogClassifications.Personal);
