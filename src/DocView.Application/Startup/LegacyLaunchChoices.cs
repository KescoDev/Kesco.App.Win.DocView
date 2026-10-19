namespace DocView.Application;

/// <summary>Visible candidate only; its identity does not grant permission to save or merge.</summary>
public sealed record LegacyLaunchCandidate(int DocumentId,string Name,string TypeName,string Number,DateOnly? Date,bool HasElectronicForm=false);
/// <summary>One hundred-row page with one provider look-ahead; no hidden rows or total count.</summary>
public sealed record LegacyLaunchChoicePage(IReadOnlyList<LegacyLaunchCandidate> Items,bool HasMore);
