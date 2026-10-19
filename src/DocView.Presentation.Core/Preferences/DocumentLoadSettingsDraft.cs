using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Detached source load/layout choices; cancel/defaults never mutate the borrowed workspace.</summary>
public sealed class DocumentLoadSettingsDraft(WorkspaceLayoutPreference original)
{
    /// <summary>Main source placement: between, left, below.</summary>
    public int MainPlacement { get; set; } = original.MessagePlacement;
    /// <summary>Default only for newly opened independent children.</summary>
    public int ChildPlacement { get; set; } = original.SubWindowMessagePlacement;
    /// <summary>Passive message read before image loading.</summary>
    public bool MessagesFirst { get; set; } = original.LoadMessagesFirst;
    /// <summary>Next document's preferred variant, independent of the current selection.</summary>
    public bool Web { get; set; } = original.ShowWebPanel;
    /// <summary>Default TIFF command toolbar; does not hide annotations.</summary>
    public bool Notes { get; set; } = original.ShowNoteBar;
    /// <summary>Single-document personal composer default, captured when a new composer opens.</summary>
    public bool PersonMessage { get; set; } = original.PersonMessage;
    /// <summary>Explicit owned-main barcode input opt-in; never enables a scanner or global hook.</summary>
    public bool CatchBarcode { get; set; } = original.CatchBarcode;
    /// <summary>Source defaults affect this draft only.</summary>
    public void Defaults() { MainPlacement = ChildPlacement = 0; MessagesFirst = Web = Notes = CatchBarcode = false; PersonMessage = true; }
    /// <summary>Merges into the latest snapshot so concurrent splitter/thumbnail changes are preserved.</summary>
    public WorkspaceLayoutPreference Build(WorkspaceLayoutPreference latest)
    {
        if (MainPlacement is < 0 or > 2 || ChildPlacement is < 0 or > 2) throw new InvalidDataException("Invalid message placement.");
        return latest with { MessagePlacement = MainPlacement, SubWindowMessagePlacement = ChildPlacement,
            LoadMessagesFirst = MessagesFirst, ShowWebPanel = Web, ShowNoteBar = Notes, PersonMessage = PersonMessage, CatchBarcode = CatchBarcode };
    }
}
