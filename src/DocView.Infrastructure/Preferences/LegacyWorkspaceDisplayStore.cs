using System.Runtime.Versioning;
using DocView.Application;
using Microsoft.Win32;

namespace DocView.Infrastructure;

/// <summary>First-launch read-only legacy layout import into the existing bounded JSON display store.</summary>
/// <remarks>Uses only current-user local registry. A present JSON always wins, including malformed JSON
/// (the presentation retains defaults and warns). Registry values are never written/deleted and no document
/// identity, path, page/scroll, authorization context, credential or DB setting is imported.</remarks>
[SupportedOSPlatform("windows")]
public sealed class LegacyWorkspaceDisplayStore(string filePath) : IWorkspaceDisplayStore
{
    private readonly string path = Path.GetFullPath(filePath);
    private readonly JsonWorkspaceDisplayStore store = new(filePath);
    /// <inheritdoc />
    public async Task<WorkspaceDisplayPreferences> ReadAsync(CancellationToken token)
    {
        if (File.Exists(path)) return await store.ReadAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var value = await Task.Run(() => ReadLegacy(token), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return value;
    }
    private static WorkspaceDisplayPreferences ReadLegacy(CancellationToken token)
    {
        using var general = Registry.CurrentUser.OpenSubKey(@"Software\Kesco\DocView\General", false);
        using var layout = Registry.CurrentUser.OpenSubKey(@"Software\Kesco\DocView\Layout", false);
        token.ThrowIfCancellationRequested();
        double? Number(RegistryKey? key, string name)
        {
            // Legacy Options store ints as their own type or invariant text; never coerce arbitrary objects.
            object? raw = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return raw is int value ? value : raw is string text && double.TryParse(text,
                System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out double parsed) ? parsed : null;
        }
        object? visible = layout?.GetValue("InfoGridVisible", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool? messages = visible is string text && bool.TryParse(text,out bool parsed) ? parsed : null;
        object? subVisible = general?.GetValue("ShowInSubWindowPushed", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool? subMessages = subVisible is string subText && bool.TryParse(subText,out bool subParsed) ? subParsed : null;
        return new LegacyWorkspaceLayout(Number(general,"ShowInMainWindow"),messages,
            Number(layout,"FoldersHeight"),Number(layout,"InfoGridWidth"),
            Number(layout,"LeftPanelWidth"),Number(layout,"WindowWidth"),Number(general,"ShowInSubWindow"),subMessages).Import();
    }
    /// <inheritdoc />
    public Task WriteAsync(WorkspaceDisplayPreferences preferences,CancellationToken token) => store.WriteAsync(preferences,token);
}
