using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Captured clean-page click for the stamp commit workflow; it grants neither write authority nor a save receipt.</summary>
/// <remarks>Caller owns immutable draft bytes/pixels through completion. Application must reserve the image against
/// unsaved edits, recheck the exact page/source review and use the guarded store. PageView records the displayed
/// mapping only; temporary rotation cannot silently replace the stored rotation. No provisional signature ID.</remarks>
public sealed record DocumentStampPlacementProposal(DocumentStampPlacementDraft Draft, DocumentStampPageReview Page,
    StampPageView PageView, StampPlacement Placement);
