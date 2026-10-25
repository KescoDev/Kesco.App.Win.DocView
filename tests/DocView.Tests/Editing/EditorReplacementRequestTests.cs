using System.Collections.Immutable;
using System.Reflection;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class EditorReplacementRequestTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualEditorRequestUsesReducedNativeMatrixForMainImageWithStoredOriginal(bool printed)
    {
        var fixture = new EditingFixture();
        var image = fixture.Image with { OriginalStorageId = 45, PrintedFormId = printed ? 7 : null, PrintedFormName = printed ? "fixture" : "" };
        var properties = fixture.Properties.Current!;
        var baseline = new DocumentEditingAccess(fixture.Origin, image, properties);
        var source = new EditingDocumentSaveSource(Guid.NewGuid(), 4, baseline);
        var capture = new EditorArchiveSaveIntent(source, new(EditingOutputFormat.Pdf, [], []));
        var target = new DocumentMergeFacts(fixture.Origin, properties, [image], image.ImageId);
        var request = capture.CreateReplacementRequest(Guid.NewGuid(), properties.ActorId, 1, target);
        Assert.False(request.Intent.MakeMain); Assert.Null(request.Intent.OriginalStorageId); Assert.Null(request.Intent.PrintedFormId);
        Assert.Same(source, request.Source); Assert.Equal(45, source.Baseline.Image.OriginalStorageId);
        Assert.Equal(image.PrintedFormId, source.Baseline.Image.PrintedFormId);
        var stage = new DocumentSaveStage(Guid.NewGuid(), 1, new(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 1000, new('A', 64)));
        var builder = typeof(SqlNativeDocumentSaveRepository).Assembly.GetType("DocView.Persistence.SqlServer.SqlArchiveImageProcedure", true)!
            .GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!;
        var wire = (ImmutableArray<DatabaseProcedureParameter>)builder.Invoke(null, [request, stage, $"~{stage.Token:D}.PDF"])!;
        Assert.Equal(0, Assert.Single(wire, value => value.Name == "@ОсновноеИзображение").Value);
        Assert.DoesNotContain(wire, value => value.Name is "@КодХранилища" or "@КодПечатнойФормы");
        Assert.Equal(image.ImageId, Assert.Single(wire, value => value.Name == "@КодИзображенияДокумента").Value);
    }

    [Fact]
    public void ChangedTargetAndSubsetCannotBecomeOrdinaryReplacement()
    {
        var fixture = new EditingFixture(); var properties = fixture.Properties.Current!;
        var source = new EditingDocumentSaveSource(Guid.NewGuid(), 1, new(fixture.Origin, fixture.Image, properties));
        var target = new DocumentMergeFacts(fixture.Origin, properties, [fixture.Image], fixture.Image.ImageId);
        var capture = new EditorArchiveSaveIntent(source, new(EditingOutputFormat.Pdf, [], []));
        Assert.Throws<DocumentSaveOperationException>(() => capture.CreateReplacementRequest(Guid.NewGuid(), properties.ActorId, 1,
            target with { Images = [fixture.Image with { ModifiedAt = fixture.Image.ModifiedAt.AddSeconds(1) }] }));
        Assert.Throws<DocumentSaveOperationException>(() => (capture with { Selection = new(EditingOutputFormat.Pdf, [Guid.NewGuid()], []) })
            .CreateReplacementRequest(Guid.NewGuid(), properties.ActorId, 1, target));
    }
}
