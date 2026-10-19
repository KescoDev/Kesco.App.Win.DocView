using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Только метаданные подписей; фактические и представленные авторы различаются, ссылки изображений и штампов с допустимым null сохраняются.</summary>
public sealed record SimulatedSearchSignature(int Type, int? ImageId, int? Author, int? RepresentedAuthor,
    DateTime? Date, int? StampId = null);

/// <summary>Собственный снимок поиска подписей с разрешённой видимостью изображений и форм и отдельным основным указателем.</summary>
/// <remarks>Accepts inconsistent records to reproduce legacy searches and DIV-027 without repairing data.
/// Stores no signed content/native resource. New tests must independently compare this evaluator to SQL predicates.</remarks>
public sealed class SimulatedSignatureSearchFacts
{
    private readonly SimulatedSearchSignature[] signatures;
    private readonly int[] visibleImages;
    private readonly bool hasForm;
    private readonly bool hasMainImage;
    /// <summary>Копирует тестовый ввод; изображение может существовать без основного указателя, как в прежней реализации.</summary>
    public SimulatedSignatureSearchFacts(IEnumerable<SimulatedSearchSignature> signatures,
        IEnumerable<int> visibleImages, bool hasForm, bool hasMainImage)
    {
        this.signatures = signatures.ToArray(); this.visibleImages = visibleImages.Distinct().ToArray();
        this.hasForm = hasForm; this.hasMainImage = hasMainImage;
    }
    /// <summary>Проверяет совокупные условия подписей без ввода-вывода и выделения содержимого изображений.</summary>
    internal bool Matches(SignatureSearchCriterion criterion)
    {
        if (criterion.RequireMainImage && !hasMainImage) return false;
        if (criterion.Kind == SignatureSearchKind.UnrestrictedImage)
            return visibleImages.Any(id => !signatures.Any(signature => signature.Type == 101 && signature.ImageId == id));
        if (criterion.Kind == SignatureSearchKind.NotAnnulled)
            return !signatures.Any(signature => signature.Type == 2) || criterion.IncludeFormCompletion && hasForm &&
                !signatures.Any(signature => signature.Type == 1 && signature.ImageId is null);
        bool Base(SimulatedSearchSignature signature)
        {
            bool kind = criterion.Kind switch
            {
                SignatureSearchKind.Annulment => signature.Type == 2 && signature.ImageId.HasValue ||
                    criterion.IncludeFormCompletion && signature.Type == 1 && signature.ImageId is null,
                SignatureSearchKind.Completion => signature.Type == 1 && signature.ImageId is null,
                SignatureSearchKind.ExceptRestriction => signature.Type != 101,
                SignatureSearchKind.Stamp => signature.Type == 100,
                SignatureSearchKind.Restriction => signature.Type == 101,
                _ => true
            };
            if (!kind) return false;
            if (criterion.Kind != SignatureSearchKind.Annulment &&
                (criterion.Scope == SignatureSearchScope.Image && signature.ImageId is null ||
                 criterion.Scope == SignatureSearchScope.Document && signature.ImageId.HasValue)) return false;
            return criterion.Date is null || (criterion.Date.Missing ? signature.Date is null : signature.Date.HasValue &&
                (criterion.Date.From is null || signature.Date >= criterion.Date.From) && (criterion.Date.Until is null || signature.Date < criterion.Date.Until));
        }
        bool Identity(SimulatedSearchSignature signature, int id) => criterion.Kind switch
        {
            SignatureSearchKind.Stamp => signature.StampId == id,
            SignatureSearchKind.Restriction => signature.Author == id,
            _ => signature.Author == id || signature.RepresentedAuthor == id
        };
        var rows = signatures.Where(Base).ToArray();
        bool positive = criterion.Ids.Count == 0 ? rows.Length != 0 : criterion.RequireAll
            ? criterion.OneSignature ? rows.Any(row => criterion.Ids.All(id => Identity(row, id)))
                : criterion.Ids.All(id => rows.Any(row => Identity(row, id)))
            : rows.Any(row => criterion.Ids.Any(id => Identity(row, id)));
        return positive == criterion.Exists;
    }
}
