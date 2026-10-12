namespace DocView.Presentation.Core;

/// <summary>Maps local navigation to packaged legacy system-folder and document artwork without filesystem access.</summary>
public static class LocalFileTreeIcon
{
    /// <summary>SystemFolder=0, OpenSystemFolder=1, existing document/type artwork=13.</summary>
    public static int Index(bool directory, bool expanded) => directory ? expanded ? 1 : 0 : 13;
}
