using System.IO;
using System.Text.Json;

// Read only the two splitter preferences, never DS values or the complete preference payload.
internal sealed record LayoutPreferenceSnapshot(bool Known, double? LeftFraction, double? TreeHeight, string Reason)
{
    internal static LayoutPreferenceSnapshot Read()
    {
        try
        {
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DocView","display-profiles.json");
            if(!File.Exists(path))return new(false,null,null,"PreferenceFileAbsent");
            if(new FileInfo(path).Length>65536)return new(false,null,null,"PreferenceFileExceedsBound");
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var document=JsonDocument.Parse(file);
            var layout=document.RootElement.GetProperty("Layout");
            return new(true,layout.GetProperty("LeftFraction").GetDouble(),layout.GetProperty("TreeHeight").GetDouble(),"");
        }
        catch(Exception e){return new(false,null,null,e.GetType().Name);}
    }
    // CaptureLayout persists rendered track sizes after a manual gesture. Before/after
    // layout can each round by half a physical pixel. Use their one-pixel combined
    // quantization bound, projected with the outer window width (a conservative upper
    // bound for the two content columns), rather than a dimensionless magic epsilon.
    internal bool Matches(LayoutPreferenceSnapshot other,double outerWidthPixels,double dpiScale)=>
        Known&&other.Known&&double.IsFinite(outerWidthPixels)&&outerWidthPixels>0&&double.IsFinite(dpiScale)&&dpiScale>0&&
        Math.Abs(LeftFraction!.Value-other.LeftFraction!.Value)*outerWidthPixels<=1&&
        Math.Abs(TreeHeight!.Value-other.TreeHeight!.Value)*dpiScale<=1;
    internal static int SelfTest()
    {
        var first=new LayoutPreferenceSnapshot(true,.25,100,"");
        if(!first.Matches(new(true,.2502,100.2,""),2000,2))throw new Exception("Subpixel layout quantization rejected");
        if(first.Matches(new(true,.251,100,""),2000,1)||first.Matches(new(true,.25,100.6,""),2000,2))throw new Exception("Visible preference drift accepted");
        if(first.Matches(new(false,null,null,"missing"),2000,1)||first.Matches(first,double.NaN,1))throw new Exception("Unknown layout accepted");
        Console.WriteLine("PASS dimensional layout preference rounding, visible drift and unknown rejection");return 0;
    }
}
