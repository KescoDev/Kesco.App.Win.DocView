using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Windows.Forms;
using Kesco.App.Win.DocView;
using Kesco.App.Win.DocView.Misc;

// Only a null field of this type is used. The actual legacy Context and ContextMode
// are compiled unchanged from the separately supplied legacy source checkout.
namespace Kesco.Lib.Win.Data.Temp.Objects { public class Employee { } }
internal static class Probe
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args[0] == "read")
        {
            var lines = new System.Collections.Generic.List<string>();
            var data = Clipboard.GetDataObject();
            lines.Add("Text=" + data.GetData(DataFormats.UnicodeText));
            lines.Add("TextBase64=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes((string)data.GetData(DataFormats.UnicodeText) ?? "")));
            lines.Add("HtmlBase64=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes((string)data.GetData(DataFormats.Html) ?? "")));
            lines.Add("FormatAdvertised=" + data.GetDataPresent("DocViewCopy", false));
            try
            {
                var value = data.GetData("DocViewCopy", false);
                lines.Add("ValueType=" + (value == null ? "null" : value.GetType().FullName));
                var array = value as object[];
                lines.Add("UsableLegacyPayload=" + (array != null && array.Length == 2 && array[0] is int[] && array[1] is Context));
            }
            catch (Exception error) { lines.Add("ReadError=" + error.GetType().FullName); }
            File.WriteAllLines(args[1], lines);
            return 0;
        }
        var context = new Context(ContextMode.WorkFolder, 7);
        var payload = new object[] { new int[] { 11507, 11562 }, context };
        var result = new System.Collections.Generic.List<string>();
        result.Add("ContextSerializable=" + typeof(Context).IsSerializable);
        var local = new DataObject(); local.SetText("11507,11562"); local.SetData("DocViewCopy", payload);
        result.Add("SameDataObjectPreservesReference=" + Object.ReferenceEquals(payload, local.GetData("DocViewCopy")));
        try { using (var stream = new MemoryStream()) new BinaryFormatter().Serialize(stream, payload); result.Add("Serialization=UnexpectedSuccess"); }
        catch (SerializationException) { result.Add("Serialization=SerializationException"); }
        try { Clipboard.SetDataObject(local, true); result.Add("ClipboardPersist=Returned"); }
        catch (Exception error) { result.Add("ClipboardPersist=" + error.GetType().FullName); }
        string readerFile = Path.Combine(args[1], "reader.txt");
        var start = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "read \"" + readerFile + "\"");
        start.UseShellExecute = false; start.CreateNoWindow = true;
        using (var child = Process.Start(start))
        { if (!child.WaitForExit(10000)) { child.Kill(); throw new TimeoutException("Reader timeout"); } if(child.ExitCode != 0) throw new Exception("Reader failed"); }
        File.WriteAllLines(Path.Combine(args[1], "writer.txt"), result);
        var observed = File.ReadAllLines(readerFile);
        return result.Contains("ContextSerializable=False") && result.Contains("SameDataObjectPreservesReference=True") &&
            result.Contains("Serialization=SerializationException") && result.Contains("ClipboardPersist=Returned") &&
            Array.IndexOf(observed, "Text=11507,11562") >= 0 && Array.IndexOf(observed, "FormatAdvertised=True") >= 0 &&
            Array.IndexOf(observed, "ValueType=null") >= 0 && Array.IndexOf(observed, "UsableLegacyPayload=False") >= 0 ? 0 : 1;
    }
}
