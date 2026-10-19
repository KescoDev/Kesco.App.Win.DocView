using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Исходная обрезка редактора, зафиксированная до административного диалога и любого ожидания полномочий.</summary>
public sealed record DocumentStampCropCapture(EditingDocumentSaveSource Source, Guid Page, EditingRectangle Bounds)
{
    public override string ToString() => nameof(DocumentStampCropCapture);
}
public interface IEditingStampBitmapEncoder
{
    Task<byte[]> EncodeStampBmpAsync(PageFrame frame, double dpiX, double dpiY, CancellationToken token);
}
public interface IStampAdministratorReader
{
    Task<bool> IsDomainAdministratorAsync(CancellationToken token);
}
public interface IDocumentStampMaintenanceStore
{
    Task<IReadOnlyList<StampMaintenanceCatalogItem>> ReadCatalogAsync(CancellationToken token);
    Task<int> CreateAsync(string name, string nameEn, byte[] bmp, CancellationToken token);
    Task ReplaceAsync(int id, string name, string nameEn, byte[] bmp, CancellationToken token);
    Task SetCreatorRightsAsync(int id, int actorId, CancellationToken token);
    Task AddCreatorRuleAsync(int id, int actorId, CancellationToken token);
    Task SetNameAsync(int id, string name, bool english, CancellationToken token);
}
public sealed record StampMaintenanceCatalogItem(int Id, string Name, string NameEn);
public enum StampMaintenanceStage { None, Catalog, CreatorRights, CreatorRule, RussianName, EnglishName }
public enum StampMaintenanceOutcome { Completed, Refused, Unknown, Partial }
public sealed record StampMaintenanceResult(Guid Intent, int? StampId, StampMaintenanceStage Confirmed,
    StampMaintenanceOutcome Outcome)
{
    public override string ToString() => nameof(StampMaintenanceResult);
}

/// <summary>Одна явная операция каталога с сохранением прежних границ создания, прав и правила без повторения.</summary>
public sealed class DocumentStampMaintenanceService(IDocumentStampMaintenanceStore store)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Guid, StampMaintenanceResult> attempts = [];
    private readonly Dictionary<Guid, string> identities = [];
    private int waiting;
    public async Task<StampMaintenanceResult> SaveAsync(Guid intent, int actorId, int? replaceId,
        string name, string nameEn, byte[] bmp, Func<CancellationToken, Task<bool>> freshAuthority, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bmp); ArgumentNullException.ThrowIfNull(freshAuthority);
        name = name.Trim(); nameEn = nameEn.Trim();
        if (intent == Guid.Empty || actorId <= 0 || replaceId is <= 0 || name.Length is < 1 or > 50 || nameEn.Length is < 1 or > 50 ||
            bmp.Length is < 54 or > StampBmpProtocol.MaximumBytes || bmp[0] != 'B' || bmp[1] != 'M')
            throw new ArgumentException("Invalid administrative stamp capture.");
        bmp = (byte[])bmp.Clone();
        string identity = $"{actorId}:{replaceId}:{name.Length}:{name}:{nameEn.Length}:{nameEn}:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bmp))}";
        if (Interlocked.Increment(ref waiting) > 9) { Interlocked.Decrement(ref waiting); throw new InvalidOperationException("Stamp maintenance is busy."); }
        bool entered = false;
        using var budget = new DatabaseAwareDeadline(TimeSpan.FromMinutes(5));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, budget.Token);
        var result = new StampMaintenanceResult(intent, replaceId, StampMaintenanceStage.None, StampMaintenanceOutcome.Refused);
        bool dispatch = false;
        try
        {
            await gate.WaitAsync(deadline.Token).ConfigureAwait(false); entered = true;
            // Любой уже пройденный барьер записи возвращает наблюдение, никогда не создавая и не перезаписывая штамп.
            if (attempts.TryGetValue(intent, out var known))
            { if (identities[intent] != identity) throw new ArgumentException("Administrative intent was changed."); return known; }
            if (attempts.Count >= 16) throw new InvalidOperationException("Review unresolved administrative operations before continuing.");
            if (!await freshAuthority(deadline.Token).ConfigureAwait(false)) return result;
            deadline.Token.ThrowIfCancellationRequested();
            identities.Add(intent, identity); attempts.Add(intent, result with { Outcome = StampMaintenanceOutcome.Unknown }); dispatch = true;
            int id;
            if (replaceId is { } existing)
            { await store.ReplaceAsync(existing, name, nameEn, bmp, deadline.Token).ConfigureAwait(false); id = existing; }
            else id = await store.CreateAsync(name, nameEn, bmp, deadline.Token).ConfigureAwait(false);
            if (id <= 0) throw new InvalidDataException("Unconfirmed catalog identity.");
            result = result with { StampId = id, Confirmed = StampMaintenanceStage.Catalog };
            if (replaceId is null)
            {
                if (!await freshAuthority(deadline.Token).ConfigureAwait(false)) return attempts[intent] = result with { Outcome = StampMaintenanceOutcome.Partial };
                await store.SetCreatorRightsAsync(id, actorId, deadline.Token).ConfigureAwait(false);
                result = result with { Confirmed = StampMaintenanceStage.CreatorRights };
                if (!await freshAuthority(deadline.Token).ConfigureAwait(false)) return attempts[intent] = result with { Outcome = StampMaintenanceOutcome.Partial };
                await store.AddCreatorRuleAsync(id, actorId, deadline.Token).ConfigureAwait(false);
                result = result with { Confirmed = StampMaintenanceStage.CreatorRule };
            }
            // StampEditDialog.btnOK записывает изменённые поля RU и EN двумя отдельными исходными командами.
            if (!await freshAuthority(deadline.Token).ConfigureAwait(false)) return attempts[intent] = result with { Outcome = StampMaintenanceOutcome.Partial };
            await store.SetNameAsync(id, name, false, deadline.Token).ConfigureAwait(false);
            result = result with { Confirmed = StampMaintenanceStage.RussianName };
            if (!await freshAuthority(deadline.Token).ConfigureAwait(false)) return attempts[intent] = result with { Outcome = StampMaintenanceOutcome.Partial };
            await store.SetNameAsync(id, nameEn, true, deadline.Token).ConfigureAwait(false);
            result = result with { Confirmed = StampMaintenanceStage.EnglishName };
            return attempts[intent] = result with { Outcome = StampMaintenanceOutcome.Completed };
        }
        catch when (dispatch)
        {
            // Отмена или ошибка транспорта после любой записи является наблюдением, а не разрешением повтора.
            return attempts[intent] = result with { Outcome = StampMaintenanceOutcome.Unknown };
        }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref waiting); }
    }
}
