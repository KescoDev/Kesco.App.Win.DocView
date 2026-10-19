namespace DocView.Presentation.Core;

/// <summary>Подписи факсов используют существующий общий каталог; отсутствующие ключи точно передаются его владельцу как запрос ресурсов.</summary>
public static class FaxRecipientText
{
    /// <summary>Переводит только статические подписи; при отсутствии общих ресурсов сохраняется исходный русский текст.</summary>
    public static string Get(string source, string? language) => UiTextCatalog.Translate(source, language);
}
