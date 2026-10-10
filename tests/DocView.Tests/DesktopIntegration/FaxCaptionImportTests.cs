using DocView.Presentation.Core;

namespace DocView.Tests;

/// <summary>Exact pinned fax captions, with the existing shared Back caption retained.</summary>
public sealed class FaxCaptionImportTests
{
    [Theory]
    [InlineData("Получатель факса…", "Fax recipient…", "Faksi saaja…")]
    [InlineData("Получатель факса подтверждён.", "Fax recipient confirmed.", "Faksi saaja kinnitatud.")]
    [InlineData("Удаление отклонено до выполнения. Для нового действия обновите данные.", "Deletion refused before execution. Refresh the data before a new action.", "Kustutamisest keelduti enne käivitamist. Enne uut toimingut värskenda andmeid.")]
    [InlineData("Получатель факса", "Fax recipient", "Faksi saaja")]
    [InlineData("Поиск", "Search", "Otsi")]
    [InlineData("Назад", "Back", "Tagasi")]
    [InlineData("Далее", "Next", "Edasi")]
    [InlineData("Подтвердить номер", "Confirm number", "Kinnita number")]
    [InlineData("Отмена", "Cancel", "Tühista")]
    [InlineData("Лицо", "Person", "Isik")]
    [InlineData("Номер факса", "Fax number", "Faksi number")]
    [InlineData("Примечание", "Note", "Märkus")]
    [InlineData("Введите имя или номер (от двух символов).", "Enter a name or number (at least two characters).", "Sisesta nimi või number (vähemalt kaks märki).")]
    [InlineData("Загрузка контактов…", "Loading contacts…", "Kontaktide laadimine…")]
    [InlineData("Контакты не найдены.", "No contacts found.", "Kontakte ei leitud.")]
    [InlineData("Выберите контакт и подтвердите номер.", "Select a contact and confirm its number.", "Vali kontakt ja kinnita number.")]
    [InlineData("Проверка выбранного контакта…", "Checking the selected contact…", "Valitud kontakti kontrollimine…")]
    [InlineData("Контакт подтверждён.", "Contact confirmed.", "Kontakt kinnitatud.")]
    [InlineData("Контакт изменился или недоступен. Повторите поиск.", "Contact changed or is unavailable. Search again.", "Kontakt muutus või pole saadaval. Otsi uuesti.")]
    [InlineData("Контакты недоступны. Проверьте DS_person и права оператора.", "Contacts unavailable. Check DS_person and operator permissions.", "Kontaktid pole saadaval. Kontrolli DS_person ja operaatori õigusi.")]
    public void Captions_match_reviewed_literals_in_all_three_languages(string source, string english, string estonian)
    {
        Assert.Equal(source, UiTextCatalog.Translate(source, "ru"));
        Assert.Equal(english, UiTextCatalog.Translate(source, "en"));
        Assert.Equal(estonian, UiTextCatalog.Translate(source, "et"));
    }
}
