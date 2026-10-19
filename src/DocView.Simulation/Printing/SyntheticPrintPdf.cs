using System.Globalization;
using System.Text;
using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Искусственный вывод PDF для независимой проверки печати; не UDC и не средство отрисовки реального документа.</summary>
public sealed class SyntheticPrintPdfAdapter : IPrintAdapter
{
    private readonly SimulatedDeliveryEndpoint endpoint;
    private readonly string root;
    /// <summary>Использует закрытый выходной каталог TEMP вызывающей стороны без общих архивных ресурсов и принтера.</summary>
    public SyntheticPrintPdfAdapter(SimulatedDeliveryEndpoint endpoint, string root)
    {
        var full = Path.GetFullPath(root);
        if (!full.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Directory.Exists(full) ||
            (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Private simulator TEMP output required.");
        this.endpoint = endpoint; this.root = full;
    }
    /// <summary>Возвращает только известный путь результата намерения этого имитатора для закрытой проверки подтверждений, а не интерфейса продукта.</summary>
    public string ResolveOutput(Guid id) => id == Guid.Empty ? throw new ArgumentException("Intent required.") : Path.Combine(root, id.ToString("N") + ".pdf");
    /// <inheritdoc />
    public async ValueTask<DeliveryReceipt> SubmitAsync(IPreparedPrint preparation, CancellationToken token)
    {
        var request = preparation.Request;
        if (endpoint.Behavior is SimulatedDeliveryBehavior.Accept or SimulatedDeliveryBehavior.AcceptThenLoseReply)
        {
            var bytes = Build(request);
            await using var output = new FileStream(ResolveOutput(request.IntentId), FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, FileOptions.Asynchronous);
            await output.WriteAsync(bytes, token).ConfigureAwait(false); await output.FlushAsync(token).ConfigureAwait(false);
        }
        return await endpoint.SubmitAsync(request.IntentId, token).ConfigureAwait(false);
    }
    /// <inheritdoc />
    public ValueTask<DeliveryReceipt> ReconcileAsync(Guid intentId, int actorId, CancellationToken token) => endpoint.ReconcileAsync(intentId, token);
    /// <inheritdoc />
    public ValueTask<bool> CancelAsync(string jobId, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return ValueTask.FromResult(false); }

    private static byte[] Build(PrintRequest request)
    {
        var pages = request.Selection.Items.Where(x => x.IsSelected).SelectMany(item => item.Editing?.Pages
            .Where(page => page.IsIncluded && (item.PageChoice == OutputPageChoice.All || item.PageChoice == OutputPageChoice.Selected && item.SelectedPageIds.Contains(page.Id) ||
                item.PageChoice == OutputPageChoice.Fragment && item.Fragment?.PageId == page.Id)) ?? []).ToArray();
        if (pages.Length is <= 0 or > 100) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count {pages.Length} /Kids [{string.Join(" ", Enumerable.Range(0, pages.Length).Select(index => $"{4 + index * 2} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };
        foreach (var page in pages)
        {
            int contentId = objects.Count + 2;
            var text = $"Page {page.SourcePageIndex + 1}; copies {request.Copies}; rotation {page.Transform.QuarterTurns}; " +
                (request.ShowAnnotations ? $"Annotations shown; groups {request.AnnotationGroups.Length}" : "Annotations hidden");
            var content = $"BT /F1 12 Tf 36 750 Td ({text}) Tj ET\n";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentId} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream");
        }
        using var bytes = new MemoryStream(); var offsets = new List<long> { 0 };
        void Write(string value) { var encoded = Encoding.ASCII.GetBytes(value); bytes.Write(encoded); }
        Write("%PDF-1.4\n");
        for (int index = 0; index < objects.Count; index++)
        { offsets.Add(bytes.Position); Write($"{index + 1} 0 obj\n{objects[index]}\nendobj\n"); }
        long xref = bytes.Position; Write($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"); return bytes.ToArray();
    }
}
