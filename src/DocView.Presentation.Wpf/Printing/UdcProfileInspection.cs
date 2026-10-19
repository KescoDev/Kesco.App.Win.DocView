using System.Runtime.InteropServices;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>Чтение прежнего UDC v6 COM исключительно внутри ограниченного системного помощника печати STA.</summary>
internal static class UdcProfileInspection
{
    internal static UdcProfileSnapshot Read(string printerName)
    {
        var owned = new List<object>();
        dynamic Own(object value) { if (!owned.Contains(value, ReferenceEqualityComparer.Instance)) owned.Add(value); return value; }
        try
        {
            // TestPrinter.WripperGuid; do not guess an older v5 or PDF24 interface if this contract is unavailable.
            Type type = Type.GetTypeFromCLSID(new Guid("E81766E2-8035-4BC4-97DA-A4A4E584DBC9"), true)!;
            dynamic udc = Own(Activator.CreateInstance(type)!);
            double version = Convert.ToDouble(udc.Version);
            dynamic printers = Own(udc.Printers), printer = Own(printers[printerName]), profile = Own(printer.Profile);
            dynamic page = Own(profile.PageSetup), format = Own(profile.FileFormat), output = Own(profile.OutputLocation), callback = Own(profile.PostProcessing);
            var result = new UdcProfileSnapshot(version, Convert.ToInt32(page.ResolutionX), Convert.ToInt32(page.ResolutionY),
                Convert.ToInt32(format.ActualFormat), Convert.ToString(output.FolderPath)!, Convert.ToString(output.FileName)!,
                Convert.ToBoolean(output.OverwriteExistingFile), Convert.ToString(callback.CustomAppPath)!, Convert.ToString(callback.CustomAppParameters)!,
                Convert.ToInt32(output.Mode), Convert.ToInt32(callback.Mode));
            if (!result.IsValid()) throw new InvalidOperationException("UDC profile unavailable.");
            return result;
        }
        finally
        {
            for (int index = owned.Count - 1; index >= 0; index--)
                if (Marshal.IsComObject(owned[index])) Marshal.FinalReleaseComObject(owned[index]);
        }
    }
}
