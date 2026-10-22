using DocView.Application;
using System.Collections.Immutable;

namespace DocView.Presentation.Core;

public sealed partial class DocumentEditorViewModel
{
    /// <summary>Captures independent exact current editor bytes for the common Email/Disk working-copy form.</summary>
    public async Task<EditingOutputCopyCapture> CaptureOutputCopyAsync(bool selectedOnly, CancellationToken token)
    {
        if (!CanEdit || State is not { } state) throw new DocumentContentException("Дождитесь подготовки редактора.");
        resolving = true; Changed();
        try
        {
            var pages = state.Graph.Pages.Where(x => x.IsIncluded && (!selectedOnly || SelectedPages.Contains(x.Id))).Select(x => x.Id).ToImmutableArray();
            if (pages.IsEmpty) throw new DocumentContentException("Выберите страницы изображения.");
            var result = await view.DraftOwner.ExecuteAsync(new CaptureEditingOutputCopy(state.Graph.Revision, pages), token);
            return result.OutputCopy ?? throw new DocumentContentException("Не удалось подготовить текущую редакцию изображения.");
        }
        finally { resolving = false; Changed(); }
    }
}
