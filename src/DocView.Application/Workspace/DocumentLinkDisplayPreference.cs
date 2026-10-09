namespace DocView.Application;

/// <summary>Non-sensitive local source MenuList options; they grant no relation or document access.</summary>
public sealed record DocumentLinkDisplayPreference(int Mode = 1, int Sort = 2, int TypeGroupingThreshold = 15)
{
    /// <summary>Rejects invalid JSON values while retaining the source's full nonnegative threshold range.</summary>
    public void Validate()
    {
        if (Mode is < 0 or > 1 || Sort is < 0 or > 2 || TypeGroupingThreshold < 0)
            throw new InvalidDataException("Invalid link display preferences.");
    }
    /// <summary>Imports known legacy integers independently, retaining MenuList's negative-count clamp.</summary>
    public static DocumentLinkDisplayPreference Import(double? mode, double? sort, double? threshold)
    {
        static bool Integer(double? value) => value is { } number && double.IsFinite(number) && number == Math.Truncate(number);
        return new(Integer(mode) && mode is >= 0 and <= 1 ? (int)mode.Value : 1,
            Integer(sort) && sort is >= 0 and <= 2 ? (int)sort.Value : 2,
            Integer(threshold) && threshold is >= int.MinValue and <= int.MaxValue ? Math.Max(0, (int)threshold.Value) : 15);
    }
}
