using DocView.Domain;

namespace DocView.Application;

public sealed record TypedElectronicFormTarget60(int TypeId, int? FieldId, string Caption, string UrlTemplate);
public sealed record TypedElectronicFormMenu60(int DocumentId, int SourceTypeId, bool CanAddForm,
    IReadOnlyList<TypedElectronicFormTarget60> Children, TypedElectronicFormTarget60? Answer);

public interface ITypedElectronicFormMenuReader60
{
    Task<TypedElectronicFormMenu60?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token);
    Task<bool> HasExistingChildAsync(DocumentReadContext context, int documentId, TypedElectronicFormTarget60 target, CancellationToken token);
}

public interface ITypedElectronicFormAddress60
{
    Uri Resolve(TypedElectronicFormTarget60 target, int documentId, int? currentPersonId);
}

public sealed record TypedElectronicFormPlan60(Uri? Address, bool ConfirmationRequired = false);

/// <summary>Отдельный прежний маршрут типизированной дочерней формы или ответа, не операция дочерней формы договора обслуживания.</summary>
public sealed class TypedElectronicFormService60(ITypedElectronicFormMenuReader60 reader, ITypedElectronicFormAddress60 addresses)
{
    public Task<TypedElectronicFormMenu60?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        => reader.ReadAsync(context, documentId, token);

    public async Task<TypedElectronicFormPlan60> PrepareAsync(DocumentReadContext context, TypedElectronicFormMenu60 captured,
        TypedElectronicFormTarget60 target, int? currentPersonId, bool confirmedExisting, CancellationToken token)
    {
        if (captured.DocumentId <= 0 || target.TypeId <= 0 || target.FieldId is < 0 || currentPersonId is <= 0)
            throw new ArgumentException("Invalid typed form intent.");
        var fresh = await reader.ReadAsync(context, captured.DocumentId, token).ConfigureAwait(false);
        if (fresh is null || fresh.DocumentId != captured.DocumentId || fresh.SourceTypeId != captured.SourceTypeId ||
            !(target.FieldId is null ? fresh.Answer == target && captured.Answer == target : fresh.Children.Contains(target) && captured.Children.Contains(target)))
            throw new DocumentContentException("Тип или доступ к документу изменились. Обновите список.");
        if (target.FieldId is not null && await reader.HasExistingChildAsync(context, captured.DocumentId, target, token).ConfigureAwait(false) && !confirmedExisting)
            return new(null, true);
        token.ThrowIfCancellationRequested();
        return new(addresses.Resolve(target, captured.DocumentId, currentPersonId));
    }
}
