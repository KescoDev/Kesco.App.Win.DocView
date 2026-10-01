using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class CatalogDomainTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("L", "L")]
    [InlineData("T", "T")]
    [InlineData("LT", "LT")]
    [InlineData("TL", "TL")]
    public void Grouping_retains_exact_axis_order(string stored,string order)
    {
        var prefs=new CatalogPreferences(12,CatalogPreferences.ParseGrouping(stored));
        Assert.Equal(order,prefs.Order);
        Assert.True(prefs.Accepts(CatalogPath.Root));
        Assert.Equal(order.Length==0,prefs.ShowsDocuments(CatalogPath.Root));
    }

    [Theory]
    [InlineData("")]
    [InlineData("L:1")]
    [InlineData("|\\T:0")]
    [InlineData("|\\L:-1")]
    [InlineData("|\\T:+1")]
    [InlineData("|\\L:1\\L:2")]
    [InlineData("|\\T:1\\T:2")]
    [InlineData("|\\Q:1")]
    [InlineData("|\\L:2147483648")]
    [InlineData("|\\L:1\\T:2\\L:3")]
    public void Invalid_path_never_falls_back_to_archive_root(string value)=>
        Assert.Throws<ArgumentException>(()=>CatalogPath.Parse(value));

    [Fact]
    public void Nested_type_replaces_segment_and_canonical_path_has_value_identity()
    {
        var parent=CatalogPath.Parse("|\\L:000\\T:01");
        var child=parent.With(CatalogAxis.Type,23);
        Assert.Equal("|\\L:0\\T:23",child.Value);
        Assert.Equal(CatalogPath.Parse("|\\L:0\\T:023"),child);
        Assert.Equal(2,child.Segments.Count);
        Assert.Equal("|\\L:0\\T:1",parent.Value);
    }

    [Theory]
    [InlineData(CatalogGrouping.PersonType,"|\\L:4\\T:3","|;|\\L:4;|\\L:4\\T:1;|\\L:4\\T:2;|\\L:4\\T:3")]
    [InlineData(CatalogGrouping.TypePerson,"|\\T:3\\L:4","|;|\\T:1;|\\T:2;|\\T:3;|\\T:3\\L:4")]
    public void Route_restores_actual_type_ancestry_in_group_order(CatalogGrouping grouping,string target,string expected)
    {
        var route=CatalogRoute.Create(CatalogPath.Parse(target),new(1,grouping),[1,2,3]);
        Assert.Equal(expected.Split(';'),route.Select(x=>x.Value));
    }

    [Fact]
    public void Route_rejects_cycles_mismatched_leaves_and_excess_depth()
    {
        var path=CatalogPath.Parse("|\\T:3");var prefs=new CatalogPreferences(1,CatalogGrouping.Type);
        Assert.Throws<ArgumentException>(()=>CatalogRoute.Create(path,prefs,[1,1,3]));
        Assert.Throws<ArgumentException>(()=>CatalogRoute.Create(path,prefs,[1,2]));
        Assert.Throws<ArgumentException>(()=>CatalogRoute.Create(path,prefs,Enumerable.Range(1,129).ToArray()));
    }

    [Fact]
    public void Intermediate_lists_depend_on_explicit_sublevels_not_axis_presence()
    {
        var root=CatalogPath.Root;var person=root.With(CatalogAxis.Person,0);var leaf=person.With(CatalogAxis.Type,2);
        var prefs=new CatalogPreferences(1);
        Assert.False(prefs.ShowsDocuments(root));Assert.False(prefs.ShowsDocuments(person));Assert.True(prefs.ShowsDocuments(leaf));
        var sublevels=new CatalogPreferences(1,includeSublevels:true);
        Assert.True(sublevels.ShowsDocuments(root));Assert.True(sublevels.ShowsDocuments(person));
        Assert.False(sublevels.Accepts(root.With(CatalogAxis.Type,2)));
    }

    [Fact]
    public void Pins_preserve_legacy_csv_and_unavailable_ids_until_an_explicit_edit()
    {
        const string raw=" +10,0020,,10, 999 ";var pins=new PinnedDocumentSettings(raw);
        Assert.Equal(raw,pins.Original);Assert.Equal(new[]{10,20,999},pins.DocumentIds);Assert.False(pins.HasMalformedTokens);
        Assert.Same(pins,pins.With(10,true));Assert.Same(pins,pins.With(800,false));
        var changed=pins.With(20,false);Assert.Equal("10,999",changed.Original);
        PinnedDocumentSettings.ValidateEdit(changed,pins);
    }

    [Fact]
    public void Corrupt_pins_diagnose_but_keep_valid_read_ids_and_block_silent_repairs()
    {
        var pins=new PinnedDocumentSettings("1,bad,-2,0,3");
        Assert.True(pins.HasMalformedTokens);Assert.Equal(new[]{1,3},pins.DocumentIds);
        Assert.Throws<InvalidOperationException>(()=>pins.With(4,true));
        Assert.Throws<ArgumentException>(()=>PinnedDocumentSettings.ValidateEdit(new("1,3"),pins));
        Assert.Throws<ArgumentException>(()=>PinnedDocumentSettings.ValidateEdit(new("+1,3"),new("1")));
    }

    [Fact]
    public void Pins_enforce_storage_bound_before_a_new_value_can_be_saved()
    {
        Assert.Throws<ArgumentException>(()=>new PinnedDocumentSettings(new string('1',1001)));
        var pins=new PinnedDocumentSettings(string.Join(',',Enumerable.Range(100000000,100)));
        Assert.Throws<ArgumentException>(()=>pins.With(123456789,true));
    }

    [Fact]
    public void Caption_formatting_preserves_source_text_and_uses_legacy_standard_and_full_forms()
    {
        var data=new DocumentCaptionData(42,"Договор","Документ","A_%[1]",new(2026,10,1),"Описание");
        Assert.Equal("Договор №A_%[1] от 01.10.2026",DocumentCaptionFormatter.Standard(data));
        Assert.Equal("[42] Договор / Документ №A_%[1] от 01.10.2026 (Описание)",DocumentCaptionFormatter.Full(data));
        Assert.Equal("[42] Документ",DocumentCaptionFormatter.Full(data with{Title="",Number="",DocumentDate=null,Description=""}));
        Assert.Equal("A_%[1]",data.Number);
    }
}
