namespace DocView.Domain;

/// <summary>Непрозрачная регистрация назначения во владении платформы; не каталог и не разрешение доступа.</summary>
public readonly record struct DiskOutputDestination(Guid RegistrationId);

/// <summary>Исходное намерение Download архива; диалоги перезаписи одного редактора относятся к другому сценарию.</summary>
public enum DiskOutputCollisionIntent
{
    /// <summary>Использовать логическое имя либо первое свободное base_copy_N.extension, начиная с единицы.</summary>
    CopyName,
    /// <summary>Явно заменить файл запрошенного имени назначения атомарной локальной фиксацией.</summary>
    Replace,
    /// <summary>Сохранить существующий целевой файл и продолжить следующие элементы.</summary>
    Skip,
    /// <summary>Остановить набор на первом занятом назначении без изменения цели.</summary>
    Cancel
}

/// <summary>Неизменная дисковая отправка с существующим проверенным планом и зарегистрированным назначением.</summary>
/// <remarks>One operation ID identifies one attempt, including partial outcomes. The caller must not blindly
/// resubmit an unknown attempt. No audit, rendering, path lookup or release authorization occurs here.</remarks>
public sealed class DiskOutputRequest
{
    /// <summary>Отклоняет другие способы передачи и отсутствующие идентификаторы до вызова адаптера.</summary>
    /// <param name="operationId">Caller-owned attempt identity; not a DB identity or filename.</param>
    /// <param name="plan">Existing B14.01 Download plan, preserving the exact captured attachment order.</param>
    /// <param name="destination">Live registration whose path and lifetime belong to the platform owner.</param>
    /// <param name="collisionIntent">Explicit destination policy; CopyName remains the default. Replace requires trusted source-folder exclusion.</param>
    public DiskOutputRequest(Guid operationId, OutputPlan plan, DiskOutputDestination destination,
        DiskOutputCollisionIntent collisionIntent = DiskOutputCollisionIntent.CopyName)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (operationId == Guid.Empty || destination.RegistrationId == Guid.Empty ||
            plan.Transport != OutputTransport.Download || plan.Items.IsDefaultOrEmpty ||
            !Enum.IsDefined(collisionIntent))
            throw new ArgumentException("Invalid disk output request.");
        OperationId = operationId;
        Plan = plan;
        Destination = destination;
        CollisionIntent = collisionIntent;
    }

    /// <summary>Идентификатор попытки, общий с квитанциями подготовки и публикации.</summary>
    public Guid OperationId { get; }
    /// <summary>Точные неизменные метаданные, с которыми должны быть связаны готовые артефакты.</summary>
    public OutputPlan Plan { get; }
    /// <summary>Непрозрачное назначение; Domain не проверяет пути ОС и не наблюдает файловую систему.</summary>
    public DiskOutputDestination Destination { get; }
    /// <summary>Разрешение совпадений имён под управлением публикатора, включая текущие гонки каталога.</summary>
    public DiskOutputCollisionIntent CollisionIntent { get; }
}

/// <summary>Чистая проверка последнего наблюдения с сохранением исходной идентичности и независимых прав Download.</summary>
public static class DiskOutputReleaseReview
{
    /// <summary>Проверяет одну точную текущую строку без подстановки новых метаданных редактора в план.</summary>
    /// <remarks>Called by Application's release guard immediately before the publisher's final effect.
    /// This observation is not a lock against subsequent external source/rights changes.</remarks>
    public static DiskOutputIssue Check(OutputPlanItem item, OutputItemFacts? current)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (current is null || current.ItemId != item.ReviewedFacts.ItemId)
            return DiskOutputIssue.FactsUnavailable;
        var captured = item.ReviewedFacts;
        if (!current.Available || current.Source != captured.Source ||
            current.ContentVersion != captured.ContentVersion || current.EditingRevision != captured.EditingRevision)
            return DiskOutputIssue.SourceChanged;
        if (!current.Rights.Download)
            return DiskOutputIssue.RightsDenied;
        return current.SupportedTransports.Download ? DiskOutputIssue.None : DiskOutputIssue.UnsupportedCapability;
    }
}
