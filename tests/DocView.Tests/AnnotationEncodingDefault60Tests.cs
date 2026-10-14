using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class AnnotationEncodingDefault60Tests
{
    [Theory]
    [InlineData("{}", 65001)]
    [InlineData("{\"DocumentAnnotations\":{\"SourceCodePage\":null}}", null)]
    [InlineData("{\"DocumentAnnotations\":{\"SourceCodePage\":1251}}", 1251)]
    [InlineData("{\"DocumentAnnotations\":{\"SourceCodePage\":-1}}", null)]
    public void DefaultDoesNotOverrideExplicitOrInvalidProfiles(string json, int? expected)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json);
            Assert.Equal(expected, DocumentAnnotationRuntimeOptions.Load(path, _ => null).SourceCodePage);
        }
        finally { File.Delete(path); }
    }
}
