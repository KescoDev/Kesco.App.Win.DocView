using System.IO;
using System.Runtime.InteropServices;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Presentation.Wpf;

/// <summary>Операции WIA Automation выполняются только в изолированном системном помощнике STA, а не потоке приложения.</summary>
/// <remarks>Device defaults are preserved unless explicitly requested. Parent job bounds memory/lifetime and
/// cancels a blocking driver by terminating its owned helper. No CommonDialog, profile rewrite or server access.</remarks>
internal static class WiaScannerOperations
{
    private const string Tiff = "{B96B3CB1-0728-11D3-9D7B-0000F81EF32E}";

    internal static NativePrintResponse Execute(NativePrintCommand command)
    {
        var owned = new List<object>();
        dynamic Own(object value) { if (!owned.Contains(value, ReferenceEqualityComparer.Instance)) owned.Add(value); return value; }
        try
        {
            Type? type = Type.GetTypeFromProgID("WIA.DeviceManager");
            if (type is null) return new(DeliveryIssue.Unavailable);
            dynamic manager = Own(Activator.CreateInstance(type)!);
            dynamic infos = Own(manager.DeviceInfos);
            int count = Convert.ToInt32(infos.Count);
            if (count is < 0 or > 128) return new(DeliveryIssue.Capacity);
            var devices = new List<ScannerDevice>();
            object? chosen = null;
            for (int index = 1; index <= count; index++)
            {
                dynamic info = Own(infos[index]);
                if (Convert.ToInt32(info.Type) != 1) continue; // WiaDeviceType.ScannerDeviceType.
                string id = Convert.ToString(info.DeviceID)!;
                string name = ReadText(Own(info.Properties), 7) ?? "Scanner"; // WIA_DIP_DEV_NAME.
                if (id.Length is 0 or > 1024 || name.Length > 1024) throw new InvalidDataException();
                devices.Add(new(id, name));
                if (command.Scanner?.DeviceId == id) chosen = info;
            }
            if (command.Operation == "wia-list") return new(DeliveryIssue.None, Scanners: devices.ToArray());
            if (command.Scanner?.IsValid() != true || chosen is null) return new(DeliveryIssue.Unavailable);
            dynamic device = Own(((dynamic)chosen).Connect());
            dynamic properties = Own(device.Properties), items = Own(device.Items);
            int itemCount = Convert.ToInt32(items.Count);
            if (itemCount is < 0 or > 128) return new(DeliveryIssue.Capacity);
            var discovered = new List<ScannerItem>();
            object? selected = null;
            for (int index = 1; index <= itemCount; index++)
            {
                dynamic item = Own(items[index]);
                string id = Convert.ToString(item.ItemID)!;
                dynamic settings = Own(item.Properties);
                string name = ReadText(settings, 4098) ?? "Scan item";
                if (id.Length is 0 or > 1024 || name.Length > 1024) throw new InvalidDataException();
                discovered.Add(new(id, name, ReadInt(settings, 6147), ReadInt(settings, 6148), FindProperty(properties, 3088) is not null));
                if (command.Scanner.ItemId == id) selected = item;
            }
            if (command.Operation == "wia-items") return new(DeliveryIssue.None, ScannerItems: discovered.ToArray());
            if (command.Operation != "wia-scan" || selected is null || command.Directory is null) return new(DeliveryIssue.Invalid);
            var scope = new DirectoryInfo(command.Directory);
            if (!Path.IsPathFullyQualified(scope.FullName) || scope.FullName.StartsWith("\\\\", StringComparison.Ordinal)
                || !scope.Name.StartsWith("docview-scan-", StringComparison.Ordinal) || !scope.Exists
                || (scope.Attributes & FileAttributes.ReparsePoint) != 0 || scope.EnumerateFileSystemInfos().Any())
                return new(DeliveryIssue.Invalid);
            var capture = command.Scanner;
            dynamic scanItem = selected, scanProperties = Own(scanItem.Properties);
            if (capture.DpiX is { } dpiX) Set(scanProperties, 6147, dpiX);
            if (capture.DpiY is { } dpiY) Set(scanProperties, 6148, dpiY);
            if (capture.Feed != ScannerFeedMode.Default)
                Set(properties, 3088, capture.Feed switch { ScannerFeedMode.Flatbed => 2, ScannerFeedMode.Feeder => 1, ScannerFeedMode.DuplexFrontFirst => 1 | 4 | 8, _ => throw new InvalidDataException() });
            // Двусторонняя передача требует обеих сторон; нечётный предел не должен молча отбрасывать обратную сторону.
            int feed = ReadInt(properties, 3088) ?? 2;
            bool duplex = (feed & 4) != 0;
            if (duplex && capture.MaximumPages % 2 != 0) return new(DeliveryIssue.Invalid);
            if (FindProperty(properties, 3096) is not null) Set(properties, 3096, duplex ? 2 : 1);
            var files = new List<ScannerTransferFile>();
            int pages = 0; long total = 0;
            while (pages < capture.MaximumPages)
            {
                object transferred;
                try { transferred = scanItem.Transfer(Tiff); }
                catch (COMException error) when (error.HResult == unchecked((int)0x80210003) && files.Count > 0) { break; } // WIA_ERROR_PAPER_EMPTY.
                dynamic image = Own(transferred);
                if (!string.Equals(Convert.ToString(image.FormatID), Tiff, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(); // WIA может вернуть предпочитаемый формат вместо запрошенного TIFF.
                int frameCount = Convert.ToInt32(image.FrameCount);
                if (frameCount <= 0 || pages + frameCount > capture.MaximumPages || duplex && frameCount % 2 != 0) throw new InvalidDataException();
                string name = files.Count.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + ".tif";
                string output = Path.Combine(scope.FullName, name);
                image.SaveFile(output);
                long length = new FileInfo(output).Length;
                total += length;
                if (length <= 0 || total > 512L * 1024 * 1024) throw new InvalidDataException();
                files.Add(new(name, pages + 1, frameCount, length)); pages += frameCount;
                // Освобождаем собственные буферы изображений внешнего кода до запроса следующей страницы у драйвера.
                owned.Remove(transferred); Marshal.FinalReleaseComObject(transferred);
                if (capture.Feed == ScannerFeedMode.Flatbed || (ReadInt(properties, 3088) ?? 2) == 2) break;
            }
            return new(DeliveryIssue.None, ScannedFiles: files.ToArray());
        }
        catch (COMException) { return new(DeliveryIssue.Unavailable); }
        finally
        {
            for (int index = owned.Count - 1; index >= 0; index--)
                if (Marshal.IsComObject(owned[index])) Marshal.FinalReleaseComObject(owned[index]);
        }

        object? FindProperty(dynamic collection, int id)
        {
            int count = Convert.ToInt32(collection.Count);
            if (count is < 0 or > 512) throw new InvalidDataException();
            for (int index = 1; index <= count; index++)
            {
                dynamic property = Own(collection[index]);
                if (Convert.ToInt32(property.PropertyID) == id) return property;
            }
            return null;
        }
        string? ReadText(dynamic properties, int id) { dynamic? property = FindProperty(properties, id); return property is null ? null : Convert.ToString(property.Value); }
        int? ReadInt(dynamic properties, int id) { dynamic? property = FindProperty(properties, id); return property is null ? null : Convert.ToInt32(property.Value); }
        void Set(dynamic properties, int id, int value)
        {
            dynamic property = FindProperty(properties, id) ?? throw new InvalidDataException();
            if (Convert.ToBoolean(property.IsReadOnly)) throw new InvalidDataException();
            property.Value = value;
            if (Convert.ToInt32(property.Value) != value) throw new InvalidDataException();
        }
    }
}
