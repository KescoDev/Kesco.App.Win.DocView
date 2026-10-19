using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Защищённый источник PDF с одной постраничной базовой растровой областью, заимствованной смешанным средством записи плиток TIFF.</summary>
/// <remarks>The writer owns this guard/document through closed TIFF verification and initializes PDFium.
/// Preflight resolves Keep metadata or validates one native Burn copy without base pixels. Select borrows immutable original/converted intents;
/// first window read renders one bounded ROI, and ReleasePixels destroys it after that page's tiles.
/// No concurrency, source mutation, display cache or intermediate conversion file is allowed.</remarks>
internal sealed partial class PdfTiffOutputSource : IRasterTiffOutputSource
{
    private readonly FileStream guard;
    private readonly FpdfDocumentT document;
    private readonly IPdfAnnotationAppearance? appearance;
    private readonly PdfAnnotationAuthoring.Budget writeBudget;
    private NativeOutputPage? original, converted;
    private PdfBaseRaster? pixels;
    private bool disposed;

    private PdfTiffOutputSource(FileStream guard, FpdfDocumentT document, IPdfAnnotationAppearance? appearance,
        PdfAnnotationAuthoring.Budget writeBudget)
    { this.guard = guard; this.document = document; this.appearance = appearance; this.writeBudget = writeBudget; }

    /// <summary>Открывает только PDF с проверенным хешем и точным числом страниц без форм, шифрования и подписей.</summary>
    internal static PdfTiffOutputSource Open(NativeOutputSource facts, byte[] buffer, IPdfAnnotationAppearance? appearance,
        PdfAnnotationAuthoring.Budget writeBudget, CancellationToken token)
    {
        var guard = File.Open(facts.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read); FpdfDocumentT? document = null;
        try
        {
            if (guard.Length != facts.ExpectedBytes ||
                !StringComparer.OrdinalIgnoreCase.Equals(ClassicTiffOutputSource.Hash(guard, buffer, token), facts.Sha256))
                throw new FileMetadataMismatchException();
            document = fpdfview.FPDF_LoadDocument(facts.FilePath, null) ?? throw new InvalidDataException("PDF TIFF source cannot be opened.");
            if (fpdfview.FPDF_GetPageCount(document) != facts.ExpectedPages) throw new FileMetadataMismatchException();
            if (fpdf_formfill.FPDF_GetFormType(document) != 0 || fpdf_signature.FPDF_GetSignatureCount(document) != 0 ||
                fpdfview.FPDF_GetSecurityHandlerRevision(document) >= 0) throw new UnsupportedDocumentFeaturesException();
            token.ThrowIfCancellationRequested(); return new(guard, document, appearance, writeBudget);
        }
        catch { if (document is not null) fpdfview.FPDF_CloseDocument(document); guard.Dispose(); throw; }
    }

    /// <summary>Допускает исходное намерение в пунктах без выделения памяти; средство записи также учитывает все включённые пиксельные окна PDF.</summary>
    internal static long Validate(NativeOutputPage intent)
    {
        if (intent.Page.Pdf is null || intent.Page.Tiff is not null || intent.Page.Raster is not null ||
            intent.QuarterTurns is < 0 or > 3 || !Enum.IsDefined(intent.Annotations) || !Enum.IsDefined(intent.Color))
            throw new ArgumentException("Invalid PDF TIFF conversion intent.");
        return PdfBaseRaster.Describe(intent.Page, intent.Crop).Pixels;
    }

    /// <summary>Подтверждает сведения источника, определяет заметки Keep либо допускает Burn средствами формата до создания результата.</summary>
    internal NativeOutputPage Resolve(NativeOutputPage intent, NativeConvertedLayerBudget budget,
        PdfAnnotationAuthoring.Budget preflightBudget, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this); _ = Validate(intent); token.ThrowIfCancellationRequested();
        var page = fpdfview.FPDF_LoadPage(document, intent.Page.SourcePageIndex) ?? throw new FileMetadataMismatchException();
        try
        {
            if (PdfNativeGeometry.Read(page) != intent.Page.Pdf || fpdfview.FPDF_GetPageWidthF(page) != intent.Page.Width ||
                fpdfview.FPDF_GetPageHeightF(page) != intent.Page.Height) throw new FileMetadataMismatchException();
            var window = PdfBaseRaster.Describe(intent.Page, intent.Crop);
            var notes = intent.Annotations == NativeAnnotationOutput.Burn ? [] : ResolveLayers(page, intent, budget, window, token);
            bool nativeBurn = intent.Annotations == NativeAnnotationOutput.Burn && PreflightBurn(page, intent, preflightBudget, token);
            var raster = new NativeRasterPage(window.GridWidth, window.GridHeight, 1, window.Dpi, window.Dpi);
            return intent with
            {
                Page = new(0, window.GridWidth, window.GridHeight, window.Dpi, window.Dpi, Raster: raster),
                Crop = new(window.Left, window.Top, window.Width, window.Height, intent.Crop.FlipX, intent.Crop.FlipY),
                Edits = notes,
                RemovedOrdinals = [],
                HasModifiedLayers = !notes.IsDefaultOrEmpty,
                // Пустой Burn не имеет слоёв для сведения; сохраняем исходный монохромный режим и выбираем основу один раз.
                Annotations = intent.Annotations == NativeAnnotationOutput.Burn && !nativeBurn ? NativeAnnotationOutput.Remove : intent.Annotations,
                Color = nativeBurn ? NativePixelColor.Color : intent.Color
            };
        }
        finally { fpdfview.FPDF_ClosePage(page); }
    }

    /// <summary>Выбирает одну последовательную страницу без отрисовки; исходные пункты и преобразованная сетка имеют отдельные неизменные идентификаторы.</summary>
    internal void Select(NativeOutputPage source, NativeOutputPage resolved)
    {
        ObjectDisposedException.ThrowIf(disposed, this); ReleasePixels(); original = source; converted = resolved;
    }

    /// <inheritdoc/>
    public bool SupportsMonochrome => true;
    /// <inheritdoc/>
    public void Confirm(NativeEditingPage page)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (converted?.Page != page || original is null) throw new FileMetadataMismatchException();
        page.Raster!.Validate(page);
    }
    /// <inheritdoc/>
    public void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this); token.ThrowIfCancellationRequested();
        if (original is not { } intent) throw new InvalidOperationException("PDF TIFF source page is not selected.");
        if (pixels is null)
        {
            if (intent.Annotations == NativeAnnotationOutput.Burn && converted?.Annotations == NativeAnnotationOutput.Burn) pixels = CreateBurnRaster(intent, token);
            else
            {
                var page = fpdfview.FPDF_LoadPage(document, intent.Page.SourcePageIndex) ?? throw new FileMetadataMismatchException();
                try { pixels = PdfBaseRaster.Create(page, intent.Page, intent.Crop, token); }
                finally { fpdfview.FPDF_ClosePage(page); }
            }
        }
        pixels.ReadWindow(left, top, columns, rows, target, token);
    }
    /// <inheritdoc/>
    public void ReleasePixels() { pixels?.Dispose(); pixels = null; }
    /// <summary>Уничтожает пиксели страницы и документ до закрытия защищённого удержания источника; срок жизни PDFium принадлежит средству записи.</summary>
    public void Dispose()
    { if (disposed) return; disposed = true; ReleasePixels(); original = converted = null; fpdfview.FPDF_CloseDocument(document); guard.Dispose(); }
}
