using DocView.Application;
using DocView.Infrastructure;

namespace DocView.Tests;

public sealed class LegacyWorkspaceLayoutTests
{
    [Theory]
    [InlineData(1, true, 1)]
    [InlineData(2, true, 2)]
    [InlineData(1, false, 0)]
    [InlineData(2.5, true, 0)]
    [InlineData(-1, true, 0)]
    public void Subwindow_import_preserves_explicit_hidden_and_rejects_invalid_choices(double position,bool visible,int expected)
    {
        var value=new LegacyWorkspaceLayout(null,null,null,null,null,null,position,visible).Import();
        Assert.Equal(expected,value.Layout.SubWindowMessagePlacement);value.Validate();
    }
    [Fact]
    public void Import_retains_valid_layout_and_does_not_copy_document_identity_or_unknown_pixel_tracks()
    {
        var value = new LegacyWorkspaceLayout(2,false,245,300,360,1200).Import();
        Assert.Equal(2,value.Layout.MessagePlacement); Assert.False(value.Layout.MessagesVisible);
        Assert.Equal(245,value.Layout.TreeHeight); Assert.Equal(300,value.Layout.SideMessageWidth);
        Assert.Equal(.3,value.Layout.LeftFraction); Assert.Null(value.Layout.Window); Assert.Empty(value.Profiles);
        Assert.Equal(WorkspaceDisplayPreferences.Default.Layout.BottomMessageHeight,value.Layout.BottomMessageHeight);
    }
    [Fact]
    public void Invalid_values_fall_back_individually_without_losing_explicit_false()
    {
        var value = new LegacyWorkspaceLayout(1.5,false,double.NaN,-1,99999,0).Import();
        Assert.Equal(WorkspaceDisplayPreferences.Default.Layout with {MessagesVisible=false},value.Layout);
        new LegacyWorkspaceLayout(null,null,null,null,null,null).Import().Validate();
    }
    [Fact]
    public async Task Old_json_reopens_and_new_window_geometry_roundtrips_without_losing_columns()
    {
        string directory=Path.Combine(Path.GetTempPath(),"DocView-B19-profile-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,"display.json");var store=new JsonWorkspaceDisplayStore(path);
        var initial=new WorkspaceDisplayPreferences(new(),[WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Catalog)]);
        await store.WriteAsync(initial,default);var old=await store.ReadAsync(default);Assert.Null(old.Layout.Window);
        var updated=old with {Layout=old.Layout with {Window=new(-720,20,1032,530,false),SubWindowMessagePlacement=2}};
        await store.WriteAsync(updated,default);var reopened=await store.ReadAsync(default);
        Assert.Equal(updated.Layout,reopened.Layout);Assert.Equal(old.Profiles[0].Columns,reopened.Profiles[0].Columns);
        var bad=updated with {Layout=updated.Layout with {Window=new(0,0,double.PositiveInfinity,500,false)}};
        await Assert.ThrowsAsync<InvalidDataException>(()=>store.WriteAsync(bad,default));
        Assert.Equal(updated.Layout,(await store.ReadAsync(default)).Layout);
    }
}
