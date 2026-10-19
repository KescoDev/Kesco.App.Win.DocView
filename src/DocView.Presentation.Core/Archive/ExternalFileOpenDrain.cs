namespace DocView.Presentation.Core;

/// <summary>Ожидает принятую работу открытия; уже сообщённая окончательная ошибка не должна нарушать последующее закрытие окна.</summary>
public static class ExternalFileOpenDrain
{
    /// <summary>Завершение включает очистку подготовки; отмена вызывающего не заменяет незавершённую очистку.</summary>
    public static async Task WaitAsync(Task acceptedOpen, CancellationToken token)
    {
        try { await acceptedOpen.WaitAsync(token).ConfigureAwait(false); }
        catch (Exception) when (acceptedOpen.IsCompleted) { /* Открывающий сообщает исходный результат; завершение по-прежнему проверяет сохранённых владельцев. */ }
    }
}
