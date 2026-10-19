namespace DocView.Presentation.Core;

/// <summary>Сопоставляет локальную навигацию с включёнными изображениями системных папок и документов исходной системы без доступа к файловой системе.</summary>
public static class LocalFileTreeIcon
{
    /// <summary>SystemFolder=0, OpenSystemFolder=1, существующее изображение документа или типа=13.</summary>
    public static int Index(bool directory, bool expanded) => directory ? expanded ? 1 : 0 : 13;
}
