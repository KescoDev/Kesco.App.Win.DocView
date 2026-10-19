using System.Runtime.Versioning;
using DocView.Application;
using Microsoft.Win32;

namespace DocView.Infrastructure;

/// <summary>Импорт прежней компоновки при первом запуске только чтением в существующее ограниченное JSON-хранилище отображения.</summary>
/// <remarks>Uses only current-user local registry. A present JSON always wins, including malformed JSON
/// (the presentation retains defaults and warns). Registry values are never written/deleted and no document
/// identity, path, page/scroll, authorization context, credential or DB setting is imported.
/// Known initialized DocGrid styles are translated to typed profiles; legacy captions/raw sort never cross the port.</remarks>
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
            // Исходные Options хранят int собственным типом или текстом независимого формата; не преобразуем произвольные объекты принудительно.
            object? raw = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            return raw is int value ? value : raw is string text && double.TryParse(text,
                System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out double parsed) ? parsed : null;
        }
        object? visible = layout?.GetValue("InfoGridVisible", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool? messages = visible is string text && bool.TryParse(text,out bool parsed) ? parsed : null;
        object? subVisible = general?.GetValue("ShowInSubWindowPushed", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool? subMessages = subVisible is string subText && bool.TryParse(subText,out bool subParsed) ? subParsed : null;
        object? pages = layout?.GetValue("ShowPagesPanel", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool? showPages = pages is string pagesText && bool.TryParse(pagesText, out bool pagesParsed) ? pagesParsed : null;
        bool? Boolean(RegistryKey? key, string name) => key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string boolean &&
            bool.TryParse(boolean, out bool result) ? result : null;
        var preferences = new LegacyWorkspaceLayout(Number(general,"ShowInMainWindow"),messages,
            Number(layout,"FoldersHeight"),Number(layout,"InfoGridWidth"),
            Number(layout,"LeftPanelWidth"),Number(layout,"WindowWidth"),Number(general,"ShowInSubWindow"),subMessages,showPages)
            { LoadMessagesFirst = Boolean(layout,"LoadMessageFirst"), ShowWebPanel = Boolean(layout,"ShowWebPanel"), ShowNoteBar = Boolean(layout,"ShowNoteBar"),
                PersonMessage = Boolean(general,"PersonMessage"), CatchBarcode = Boolean(general,"CatchScan"),
                MaximumSearchResults = Number(general,"MaxSearchResults") is >0 and <=int.MaxValue and {} maximum ? (int)maximum : null }.Import();
        using var grid = layout?.OpenSubKey("DocGrid", false);
        var profiles = new List<DocumentListProfile>();
        foreach (var style in Enum.GetValues<DocumentListStyle>())
        {
            token.ThrowIfCancellationRequested();
            string? folder = LegacyDocumentListProfile.FolderFor(style);
            if (folder is null) continue;
            using var key = grid?.OpenSubKey(folder, false);
            if (key is null) continue;
            string? Text(string name) => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string text &&
                text.Length <= 4096 ? text : null;
            var columns = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in Enum.GetValues<DocView.Domain.DocumentSortField>())
                if (LegacyDocumentListProfile.NameFor(style, field) is { } name)
                {
                    // ColParams.getOption сначала переносит new{name}. Читаем без выполнения этого изменения реестра.
                    foreach (string option in new[] { name, "new" + name })
                    {
                        object? raw = key.GetValue(option, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        if (raw is not null) columns.Add(option, raw is string value && value.Length <= 4096 ? value : "");
                    }
                }
            var profile = LegacyDocumentListProfile.Import(style, Text("СтильИнициализирован"),
                Text("НаименованияСтолбцов"), Text("Сортировка"), columns);
            if (profile is not null) profiles.Add(profile);
        }
        token.ThrowIfCancellationRequested();
        using var document = Registry.CurrentUser.OpenSubKey(@"Software\Kesco\DocView\Document", false);
        var links = DocumentLinkDisplayPreference.Import(Number(document,"LinkMode"),Number(document,"LinkSort"),Number(document,"OldLinkCount"));
        var result = preferences with { Profiles = Array.AsReadOnly(profiles.ToArray()), Links = links };
        result.Validate(); return result;
    }
    /// <inheritdoc />
    public Task WriteAsync(WorkspaceDisplayPreferences preferences,CancellationToken token) => store.WriteAsync(preferences,token);
}
