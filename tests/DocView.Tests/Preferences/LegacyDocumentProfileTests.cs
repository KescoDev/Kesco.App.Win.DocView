using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class LegacyDocumentProfileTests
{
    private static Dictionary<string, string> Options() => new(StringComparer.Ordinal)
    {
        ["КодДокумента"] = "5;120;True;True;False;SQL or user caption",
        ["НазваниеДокумента"] = "1;333;True;False;False;Never translated",
        ["НомерДокумента"] = "0;90;False;False;False;Number",
        ["newНазваниеДокумента"] = "2;444;True;False;False;new caption ignored"
    };
    private const string Names = "КодДокумента;НазваниеДокумента;НомерДокумента;КодСотрудника;";

    [Fact]
    public void Source_style_identity_is_explicit_and_found_query_shares_legacy_folder_only()
    {
        Assert.Equal("FoundStyle", LegacyDocumentListProfile.FolderFor(DocumentListStyle.Found));
        Assert.Equal("FoundStyle", LegacyDocumentListProfile.FolderFor(DocumentListStyle.SavedQuery));
        Assert.Equal("DBDocsStyle", LegacyDocumentListProfile.FolderFor(DocumentListStyle.Catalog));
        Assert.Null(LegacyDocumentListProfile.FolderFor(DocumentListStyle.Document));
        Assert.Null(LegacyDocumentListProfile.FolderFor(DocumentListStyle.IncomingFax));
        Assert.Null(LegacyDocumentListProfile.FolderFor(DocumentListStyle.Mail));
        Assert.Null(LegacyDocumentListProfile.NameFor(DocumentListStyle.SharedWork, DocumentSortField.MessageAt));
        Assert.Equal("Сообщение", LegacyDocumentListProfile.NameFor(DocumentListStyle.Work, DocumentSortField.MessageAt));
    }

    [Fact]
    public void Partial_profile_preserves_new_key_priority_order_width_hidden_and_typed_sort_without_mutating_source()
    {
        var options = Options(); var before = options.ToArray();
        var value = LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", Names,
            "[НомерДокумента] DESC, [НазваниеДокумента] DESC, КодДокумента ASC", options)!;
        Assert.Equal(before, options.ToArray());
        Assert.Equal(9, value.Columns.Select(x => x.Position).Distinct().Count());
        Assert.Equal(DocumentSortField.Number, value.Columns[0].Field); Assert.False(value.Columns[0].Visible);
        Assert.Equal(DocumentSortField.Title, value.Columns[1].Field); Assert.Equal(444, value.Columns[1].Width);
        Assert.Equal(DocumentSortField.DocumentId, value.Columns[2].Field);
        Assert.Equal(new[] { new DocumentSortTerm(DocumentSortField.Title, false), new(DocumentSortField.DocumentId, true) }, value.Sort.Terms);
        Assert.Equal(WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work).Columns.Single(x => x.Field == DocumentSortField.DocumentDate).Width,
            value.Columns.Single(x => x.Field == DocumentSortField.DocumentDate).Width);
        new WorkspaceDisplayPreferences(new(), [value]).Validate();
    }

    [Theory]
    [InlineData("НомерДокумента DESC; DROP TABLE anything")]
    [InlineData("НеизвестноеПоле ASC")]
    [InlineData("НазваниеДокумента ASC, НазваниеДокумента DESC")]
    [InlineData("[НазваниеДокумента DESC")]
    [InlineData("НазваниеДокумента SIDEWAYS")]
    [InlineData("НазваниеДокумента ASC,,КодДокумента DESC")]
    public void Untrusted_sort_never_becomes_provider_text_or_partial_unknown_order(string sort)
    {
        var value = LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", Names, sort, Options())!;
        Assert.Empty(value.Sort.Terms); Assert.Equal(444, value.Columns.Single(x => x.Field == DocumentSortField.Title).Width);
    }

    [Fact]
    public void Malformed_preferred_key_does_not_resurrect_old_value_and_duplicate_indexes_normalize_stably()
    {
        var options = Options(); options["newНазваниеДокумента"] = "";
        options["НомерДокумента"] = "5;-1;invalid;False;False;ignored";
        var value = LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", Names + "КодДокумента;", "", options)!;
        Assert.Equal(210, value.Columns.Single(x => x.Field == DocumentSortField.Title).Width);
        Assert.Equal(90, value.Columns.Single(x => x.Field == DocumentSortField.Number).Width);
        Assert.True(value.Columns.Single(x => x.Field == DocumentSortField.Number).Visible);
        Assert.Equal(Enumerable.Range(0, 9), value.Columns.Select(x => x.Position));
        Assert.Equal(9, value.Columns.Select(x => x.Field).Distinct().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("False")]
    [InlineData("broken")]
    public void Uninitialized_profile_is_not_synthesized(string? initialized) =>
        Assert.Null(LegacyDocumentListProfile.Import(DocumentListStyle.Work, initialized, Names, "", Options()));

    [Fact]
    public void Oversized_and_absent_profiles_do_not_partially_import()
    {
        Assert.Null(LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", new string('x', 4097), "", Options()));
        Assert.Null(LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", Names, "", new Dictionary<string, string>()));
        var options = Options(); options["КодДокумента"] = new string('x', 4097);
        Assert.Null(LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", Names, "", options));
        Assert.Null(LegacyDocumentListProfile.Import(DocumentListStyle.DiskImages, "True", Names, "", Options()));
    }

    [Fact]
    public async Task Imported_found_and_query_start_from_same_source_then_roundtrip_independent_confirmed_edits()
    {
        var options = Options();
        var found = LegacyDocumentListProfile.Import(DocumentListStyle.Found, "True", Names, "КодДокумента DESC", options)!;
        var query = LegacyDocumentListProfile.Import(DocumentListStyle.SavedQuery, "True", Names, "КодДокумента DESC", options)!;
        Assert.Equal(found.Columns, query.Columns); Assert.Equal(found.Sort, query.Sort);
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-import-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new JsonWorkspaceDisplayStore(path);
            var edited = query with { Columns = query.Columns.Select(x => x.Field == DocumentSortField.Title ? x with { Width = 777 } : x).ToArray() };
            await store.WriteAsync(new(new(), [found, edited]), default);
            var restored = await store.ReadAsync(default);
            Assert.Equal(444, restored.Profiles[0].Columns.Single(x => x.Field == DocumentSortField.Title).Width);
            Assert.Equal(777, restored.Profiles[1].Columns.Single(x => x.Field == DocumentSortField.Title).Width);
            Assert.Equal(found.Sort, restored.Profiles[0].Sort); restored.Validate();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void All_hidden_known_work_fields_restore_accessible_defaults()
    {
        var columns = WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work).Columns;
        var names = columns.Select(x => LegacyDocumentListProfile.NameFor(DocumentListStyle.Work, x.Field)!).ToArray();
        var options = names.Select((x, i) => (x, raw: $"{i};120;False;False;False;ignored"))
            .ToDictionary(x => x.x, x => x.raw);
        var value = LegacyDocumentListProfile.Import(DocumentListStyle.Work, "True", string.Join(';', names), "", options)!;
        Assert.All(value.Columns, x => Assert.True(x.Visible));
    }
}
