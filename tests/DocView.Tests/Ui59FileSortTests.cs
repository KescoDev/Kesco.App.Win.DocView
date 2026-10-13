using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class Ui59FileSortTests
{
    [Theory]
    [InlineData(IncomingFileSortField.Name, true)]
    [InlineData(IncomingFileSortField.Name, false)]
    [InlineData(IncomingFileSortField.ChangedDate, true)]
    [InlineData(IncomingFileSortField.ChangedDate, false)]
    public async Task SortingOccursBeforePagingWithStableGlobalOrder(IncomingFileSortField field, bool ascending)
    {
        string directory = Path.Combine(Path.GetTempPath(), "DocView.B59.Sort." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 204; i >= 0; i--)
            {
                string path = Path.Combine(directory, $"{i:000}.tif");
                await File.WriteAllBytesAsync(path, [0]); File.SetLastWriteTimeUtc(path, epoch.AddMinutes(204-i));
            }
            await using var source = new DirectoryIncomingFileSource(directory, IncomingFolderKind.SystemFolder, Guid.NewGuid());
            var rows = new List<IncomingFile>(); string? cursor = null; int reads = 0;
            var sort = new IncomingFileSort(field, ascending);
            do
            {
                var page = await source.ListSortedAsync(sort, cursor, default);
                Assert.InRange(page.Items.Length, 1, 100);
                rows.AddRange(page.Items); cursor = page.Continuation; reads++;
                if (cursor is not null)
                    await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await source.ListSortedAsync(sort with { Ascending = !ascending }, cursor, default));
            } while (cursor is not null);
            Assert.Equal(3, reads); Assert.Equal(205, rows.Select(row => row.RelativeName).Distinct().Count());
            bool namesAscending = field == IncomingFileSortField.Name ? ascending : !ascending;
            var expected = Enumerable.Range(0,205).Select(i => $"{i:000}.tif").ToArray();
            Assert.Equal(namesAscending ? expected : expected.Reverse(), rows.Select(row => row.RelativeName));
        }
        finally { Directory.Delete(directory, true); }
    }
}
