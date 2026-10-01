using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests;

/// <summary>Metadata predicates preserve inclusive ranges and single-image correlation without decoding files.</summary>
public sealed class ImageMetadataSearchTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return ["<Option name=\"Image.КоличествоСтраниц\" min=\"20\"/>",new[]{1,2,3}];
        yield return ["<Option name=\"Image.КоличествоСтраниц\" max=\"1\"/>",new[]{1,5}];
        yield return ["<Option name=\"Image.КоличествоСтраниц\" min=\"20\" max=\"20\"/>",new[]{1,2,3}];
        yield return ["<Option name=\"Image.КоличествоСтраниц\" min=\"21\" max=\"20\"/>",Array.Empty<int>()];
        yield return ["<Option name=\"Image.РазмерИзображения\" min=\"100\" max=\"100\"/>",new[]{1,3}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\" value=\"1\"/>",new[]{1,3,5}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\" value=\"2\"/>",new[]{1,2}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\" value=\"3\"/>",new[]{1,2,3,5}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\" value=\"0\"/>",new[]{1,2,3,5}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\"/>",new[]{1,2,3,5}];
        yield return ["<Option name=\"Image.РазмерИзображения\" max=\"100\"/><Option name=\"Image.КоличествоСтраниц\" min=\"20\"/>",new[]{3}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\" value=\"2\"/><Option name=\"Image.Хранилище\" value=\"1\"/>",new[]{2}];
        yield return ["<Option name=\"Image.ТипФайлаИзображения\" value=\"2\"/><Option name=\"Image.НеВХранилище\" value=\"2\"/>",new[]{2}];
        yield return ["<Option name=\"Image.РазмерИзображения\" min=\"-10\" max=\"0\"/>",new[]{5}];
        yield return ["<Option name=\"Image.РазмерИзображения\" min=\"2147483647\"/>",Array.Empty<int>()];
    }
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task XmlPredicatesMatchOneImage(string options,int[] expected)
    {
        var analysis=Analyze(options);
        Assert.All(analysis.Review,row=>Assert.Null(row.Problem));
        var store=new SimulatedFoundSearchStore(Enumerable.Range(1,5).Select(id=>new FoundDocument(id,"document","type","number",null)),
            imageMetadata:new Dictionary<int,IReadOnlyList<SimulatedImageMetadata>>
            {
                [1]=[new(1,100,1,StoredImageFormatSelection.Tiff),new(2,2000,20,StoredImageFormatSelection.Pdf)],
                [2]=[new(1,2000,20,StoredImageFormatSelection.Pdf)], [3]=[new(2,100,20,StoredImageFormatSelection.Tiff)],
                [4]=[], [5]=[new(0,0,0,StoredImageFormatSelection.Tiff)]
            });
        await store.SearchCriteriaAsync(new(analysis.Criteria,FoundSearchMode.Replace),default);
        Assert.Equal(expected,(await store.ReadAsync(new(),default)).Items.Select(x=>x.DocumentId));
    }
    [Theory]
    [InlineData("<Option name=\"Image.КоличествоСтраниц\"/>")]
    [InlineData("<Option name=\"Image.РазмерИзображения\" min=\"1.5\"/>")]
    [InlineData("<Option name=\"Image.РазмерИзображения\" min=\"1 MB\"/>")]
    [InlineData("<Option name=\"Image.КоличествоСтраниц\" min=\"1 OR 1=1\"/>")]
    [InlineData("<Option name=\"Image.РазмерИзображения\" min=\"2147483648\"/>")]
    [InlineData("<Option name=\"Image.ТипФайлаИзображения\" value=\"4\"/>")]
    [InlineData("<Option name=\"Image.ТипФайлаИзображения\" value=\"01\"/>")]
    [InlineData("<Option name=\"Image.КоличествоСтраниц\" min=\"1\"/><Option name=\"Image.КоличествоСтраниц\" min=\"2\"/>")]
    public void InvalidOrUnsupportedValuesNeedExplicitReview(string options)
    {
        var result=Analyze(options);
        Assert.Empty(result.Criteria); Assert.All(result.Review,row=>Assert.NotNull(row.Problem));
    }
    [Fact]
    public void DomainRetainsInclusiveBoundsAndRejectsUnknownKinds()
    {
        var range=new ImageRangeCriterion(ImageMeasurement.SizeBytes,100,200);
        Assert.True(range.Matches(100)); Assert.True(range.Matches(200)); Assert.False(range.Matches(99)); Assert.False(range.Matches(201));
        Assert.Throws<ArgumentException>(()=>new ImageRangeCriterion(ImageMeasurement.Pages,null,null));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new ImageFormatCriterion((StoredImageFormatSelection)99));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new ImageRangeCriterion((ImageMeasurement)99,0,1));
    }
    internal static DocView.Application.SearchXmlAnalysis Analyze(string options)=>
        new SearchXmlAnalyzer(new LegacySearchXmlAdapter()).Analyze("<Options>"+options+"</Options>",DateTime.Today);
}
