namespace DocView.Application;

/// <summary>Несекретные локальные параметры исходного MenuList; не дают доступа к связям и документам.</summary>
public sealed record DocumentLinkDisplayPreference(int Mode = 1, int Sort = 2, int TypeGroupingThreshold = 15)
{
    /// <summary>Отклоняет неверные значения JSON, сохраняя весь исходный неотрицательный диапазон порога.</summary>
    public void Validate()
    {
        if (Mode is < 0 or > 1 || Sort is < 0 or > 2 || TypeGroupingThreshold < 0)
            throw new InvalidDataException("Invalid link display preferences.");
    }
    /// <summary>Независимо импортирует известные прежние целые числа, сохраняя приведение отрицательного количества MenuList к нулю.</summary>
    public static DocumentLinkDisplayPreference Import(double? mode, double? sort, double? threshold)
    {
        static bool Integer(double? value) => value is { } number && double.IsFinite(number) && number == Math.Truncate(number);
        return new(Integer(mode) && mode is >= 0 and <= 1 ? (int)mode.Value : 1,
            Integer(sort) && sort is >= 0 and <= 2 ? (int)sort.Value : 2,
            Integer(threshold) && threshold is >= int.MinValue and <= int.MaxValue ? Math.Max(0, (int)threshold.Value) : 15);
    }
}
