namespace DocView.Domain;

/// <summary>Текущие исходные значения типа для реквизитов нового документа, а не права сохранённого документа.</summary>
/// <remarks>FormPresent==2 only offers the original post-save EForm route. The route still requires its own
/// current access/server checks. Nullable protection preserves an absent legacy byte field without guessing.</remarks>
public sealed record DocumentCreationTypeOptions(int TypeId, bool HasCustomName, bool? DefaultProtection, bool OffersElectronicForm)
{
    /// <summary>Явно применяет исходные значения при переходе к проверке реквизитов, сохраняя пользовательский исходный черновик.</summary>
    /// <remarks>Does not copy name/number/date/persons from a type. A disabled custom name remains private raw input;
    /// DocumentCreationRules excludes it from the separately normalized candidate sent to the provider.</remarks>
    public DocumentPropertyDraft ApplyForRequisitesReview(DocumentPropertyDraft input)
    {
        ArgumentNullException.ThrowIfNull(input); ArgumentNullException.ThrowIfNull(input.Values);
        if (TypeId <= 0 || input.Values.TypeId != TypeId) throw new ArgumentException("Creation type does not match input.");
        return input with
        {
            UseCustomName = HasCustomName && input.UseCustomName,
            Values = input.Values with { Protected = DefaultProtection ?? input.Values.Protected }
        };
    }
}
