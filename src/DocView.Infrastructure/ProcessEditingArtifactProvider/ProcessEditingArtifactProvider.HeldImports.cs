using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class ProcessEditingArtifactProvider
{
    /// <summary>Выполняется внутри одного существующего допуска подготовки без вложенного захвата последовательной блокировки.</summary>
    private async Task<IEditingArtifactLease> PrepareHeldImportsAsync(
        ImmutableArray<(FileStream Source, string Format)> held, CancellationToken token)
    {
        if (held.Length == 1)
            return await PrepareOneAsync(string.Empty, held[0].Format, held[0].Source.Length, 0, token,
                heldSource: held[0].Source).ConfigureAwait(false);
        var inputs = new List<IEditingArtifactLease>(held.Length);
        IEditingArtifactLease? result = null;
        bool transferred = false;
        try
        {
            // До анализа всех зафиксированных удерживаемых источников не существует объединённого файла и архивного действия.
            foreach (var value in held)
                inputs.Add(await PrepareOneAsync(string.Empty, value.Format, value.Source.Length, 0, token,
                    heldSource: value.Source).ConfigureAwait(false));
            var pages = ImmutableArray.CreateBuilder<EditingPage>();
            foreach (var input in inputs)
                for (int index = 0; index < input.NativePages.Length; index++)
                {
                    if (pages.Count >= DocumentEditingState.MaximumPages)
                        throw new DocumentContentException("Набор превышает допустимое число страниц.");
                    var geometry = input.NativePages[index];
                    pages.Add(new(Guid.NewGuid(), input.Id, index, geometry, new(0), geometry.Bounds));
                }
            var format = held.All(value => value.Format == "TIF") ? EditingOutputFormat.Tiff : EditingOutputFormat.Pdf;
            var graph = new DocumentEditingState(pages.ToImmutable(), format).Snapshot();
            result = await PrepareOutputCoreAsync(graph, inputs.ToImmutableArray(), token).ConfigureAwait(false);
            // Очистка должна завершиться успешно до возврата объединённого артефакта сохранению. Права удержания с ошибкой остаются
            // зарегистрированы у того же поставщика, включая объединённый вывод, для повторного закрытия владельцем.
            foreach (var input in inputs) await input.DisposeAsync().ConfigureAwait(false);
            transferred = true; return result;
        }
        finally
        {
            if (!transferred)
            {
                bool failed = false;
                if (result is not null) try { await result.DisposeAsync().ConfigureAwait(false); } catch { failed = true; }
                foreach (var input in inputs) try { await input.DisposeAsync().ConfigureAwait(false); } catch { failed = true; }
                if (failed) throw new DocumentContentException("Освобождение файлов набора не завершено. Сохранение не начато.");
            }
        }
    }
}
