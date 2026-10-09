using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class DocumentColumnCaptionTests
{
    [Theory]
    [InlineData("Название", "Title")]
    [InlineData("Название [1]", "Title [1]")]
    [InlineData("Название [5]", "Title [5]")]
    public void Known_typed_header_preserves_sort_priority_without_changing_profile(string source, string expected)
    {
        Assert.True(DocumentColumnCaption.TryTranslate(DocumentSortField.Title, source, "en", out string translated));
        Assert.Equal(expected, translated);
        Assert.True(DocumentColumnCaption.TryTranslate(DocumentSortField.Title, source, "ru", out translated));
        Assert.Equal(source, translated);
    }
    [Theory]
    [InlineData("Отмена")]
    [InlineData("SQL: Название")]
    [InlineData("Название [0]")]
    [InlineData("Название [6]")]
    [InlineData("Название [01]")]
    [InlineData("Название [1] user data")]
    [InlineData("Название\n[1]")]
    [InlineData(null)]
    public void Arbitrary_or_malformed_caption_is_rejected(string? source)
    {
        Assert.False(DocumentColumnCaption.TryTranslate(DocumentSortField.Title, source, "en", out string translated));
        Assert.Equal(source ?? "", translated);
    }
    [Fact]
    public void Mismatched_field_and_unsupported_language_are_not_guessed()
    {
        Assert.False(DocumentColumnCaption.TryTranslate(DocumentSortField.DocumentId, "Название [1]", "en", out _));
        Assert.False(DocumentColumnCaption.TryTranslate(DocumentSortField.Title, "Название", "de", out _));
        Assert.False(DocumentColumnCaption.TryTranslate((DocumentSortField)999, "Название", "en", out _));
    }
}
