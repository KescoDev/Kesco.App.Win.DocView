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
    internal bool Matches(LayoutPreferenceSnapshot other)=>Known&&other.Known&&Math.Abs(LeftFraction!.Value-other.LeftFraction!.Value)<0.00001&&Math.Abs(TreeHeight!.Value-other.TreeHeight!.Value)<3;
}
