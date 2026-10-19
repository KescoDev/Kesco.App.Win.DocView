namespace DocView.Application;

/// <summary>Явные несекретные прежние значения компоновки HKCU; исходные объекты реестра не попадают в представление.</summary>
public sealed record LegacyWorkspaceLayout(double? MessagePlacement, bool? MessagesVisible,
    double? TreeHeight, double? SideMessageWidth, double? LeftPanelWidth, double? WindowWidth,
    double? SubWindowMessagePlacement = null, bool? SubWindowMessagesVisible = null, bool? ShowPagesPanel = null)
{
    /// <summary>Известные исходные локальные ключи компоновки; отсутствие сохраняет исходные значения по умолчанию.</summary>
    public bool? LoadMessagesFirst { get; init; }
    /// <summary>Только исходная настройка основного окна ShowWebPanel; веб-адрес не импортируется.</summary>
    public bool? ShowWebPanel { get; init; }
    /// <summary>Исходная настройка панели TIFF, а не сохранённый фильтр отображения аннотаций.</summary>
    public bool? ShowNoteBar { get; init; }
    /// <summary>Известная исходная настройка получателей, не связанная с полномочиями.</summary>
    public bool? PersonMessage { get; init; }
    /// <summary>Известная исходная настройка штрихкодов CatchScan; импорт не запускает приёмник.</summary>
    public bool? CatchBarcode { get; init; }
    /// <summary>Исходный General.MaxSearchResults; неверное значение сохраняет исходное значение по умолчанию 500.</summary>
    public int? MaximumSearchResults { get; init; }
    /// <summary>Импортирует отдельно допустимые значения; пиксельные расстояния разделителей без общего размера намеренно исключены.</summary>
    public WorkspaceDisplayPreferences Import()
    {
        var defaults = WorkspaceDisplayPreferences.Default.Layout;
        static double Valid(double? value,double fallback,double min,double max) =>
            value is { } number && double.IsFinite(number) && number >= min && number <= max ? number : fallback;
        double ratio = WindowWidth is > 0 && LeftPanelWidth is { } width ? width / WindowWidth.Value : defaults.LeftFraction;
        var value = defaults with
        {
            MessagePlacement = MessagePlacement is { } placement && placement == Math.Truncate(placement) ? (int)Valid(placement,defaults.MessagePlacement,0,2) : defaults.MessagePlacement,
            SubWindowMessagePlacement = SubWindowMessagesVisible is not false && SubWindowMessagePlacement is { } sub && sub == Math.Truncate(sub)
                ? (int)Valid(sub,defaults.SubWindowMessagePlacement,0,2) : defaults.SubWindowMessagePlacement,
            MessagesVisible = MessagesVisible ?? defaults.MessagesVisible,
            ShowPagesPanel = ShowPagesPanel ?? defaults.ShowPagesPanel,
            LoadMessagesFirst = LoadMessagesFirst ?? defaults.LoadMessagesFirst,
            ShowWebPanel = ShowWebPanel ?? defaults.ShowWebPanel,
            ShowNoteBar = ShowNoteBar ?? defaults.ShowNoteBar,
            PersonMessage = PersonMessage ?? defaults.PersonMessage,
            CatchBarcode = CatchBarcode ?? defaults.CatchBarcode,
            MaximumSearchResults = MaximumSearchResults is >0 ? MaximumSearchResults.Value : defaults.MaximumSearchResults,
            TreeHeight = Valid(TreeHeight,defaults.TreeHeight,40,2000),
            SideMessageWidth = Valid(SideMessageWidth,defaults.SideMessageWidth,80,3000),
            LeftFraction = Valid(ratio,defaults.LeftFraction,.1,.75)
        };
        var result = new WorkspaceDisplayPreferences(value, []); result.Validate(); return result;
    }
}
