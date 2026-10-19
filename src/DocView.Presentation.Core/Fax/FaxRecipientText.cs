namespace DocView.Presentation.Core;

/// <summary>Fax captions use the existing shared catalog; missing keys are an exact resource handoff to its owner.</summary>
public static class FaxRecipientText
{
    /// <summary>Translates static captions only; missing shared resources retain original Russian text.</summary>
    public static string Get(string source, string? language) => UiTextCatalog.Translate(source, language);
}
