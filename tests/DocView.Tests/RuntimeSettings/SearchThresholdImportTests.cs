using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Tests.RuntimeSettings;

public sealed class SearchThresholdImportTests
{
    [Theory]
    [InlineData(null,500)][InlineData(0,500)][InlineData(-1,500)][InlineData(250,250)][InlineData(1000,1000)]
    public void OriginalThresholdIsReadOnlyAndUnrelatedDraftMergeRetainsIt(int? original,int expected)
    {
        var imported=new LegacyWorkspaceLayout(null,null,null,null,null,null){MaximumSearchResults=original}.Import();
        Assert.Equal(expected,imported.Layout.MaximumSearchResults);
        var draft=new DocumentLoadSettingsDraft(imported.Layout);draft.Defaults();
        Assert.Equal(expected,draft.Build(imported.Layout).MaximumSearchResults);
    }
    [Fact]
    public void CorruptCurrentJsonThresholdCannotReachCallbackRefinement()
    {Assert.Throws<InvalidDataException>(()=>new WorkspaceDisplayPreferences(new(){MaximumSearchResults=0},[]).Validate());}
}
