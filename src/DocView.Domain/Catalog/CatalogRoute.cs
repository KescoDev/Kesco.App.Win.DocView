namespace DocView.Domain;

/// <summary>Constructs a lazy visible route through grouping and nested types, whose T segment is replaced rather than appended.</summary>
/// <remarks>Resolution providers supply the type's root-to-leaf ancestry. At most 128 unique ancestors prevents
/// corrupt hierarchies from creating endless expansion; no database or visual tree belongs to this rule.</remarks>
public static class CatalogRoute
{
    /// <summary>Returns each actual parent/child path from the archive root to the resolved selection.</summary>
    public static IReadOnlyList<CatalogPath> Create(CatalogPath target,CatalogPreferences preferences,IReadOnlyList<int> typeAncestry)
    {
        if(!preferences.Accepts(target)||typeAncestry.Count>128||typeAncestry.Any(x=>x<=0)||typeAncestry.Distinct().Count()!=typeAncestry.Count
            ||target.TypeId is {} type&&(typeAncestry.Count==0||typeAncestry[^1]!=type))throw new ArgumentException("Invalid catalog route.");
        var paths=new List<CatalogPath>{CatalogPath.Root};var path=CatalogPath.Root;
        foreach(var segment in target.Segments)
        {
            if(segment.Axis==CatalogAxis.Person){path=path.With(CatalogAxis.Person,segment.Id);paths.Add(path);}
            else foreach(int ancestor in typeAncestry){path=path.With(CatalogAxis.Type,ancestor);paths.Add(path);}
        }
        return paths.AsReadOnly();
    }
}
