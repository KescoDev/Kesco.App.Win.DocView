using DocView.Domain;

namespace DocView.Application;

/// <summary>Integration owner of actual native operator/unsaved-source rights; no filename/status can manufacture rights.</summary>
public interface IFaxOperatorRights
{
    /// <summary>Reads current distinct capabilities for the exact actor/fax/direction; unavailable facts must refuse.</summary>
    ValueTask<FaxRights> ReadAsync(int actorId, int faxId, FaxDirection direction, CancellationToken token);
}
