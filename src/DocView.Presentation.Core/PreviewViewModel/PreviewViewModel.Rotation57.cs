namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    /// <summary>Меняет только ориентацию области просмотра. Существующий владелец загрузки сохраняет управление отменой, кэшем и политикой отрисовки.</summary>
    public Task RotateLeftAsync() => RotateRequestedPageAsync(-1);
}
