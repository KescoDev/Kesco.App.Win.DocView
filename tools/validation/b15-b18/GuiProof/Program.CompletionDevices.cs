using System.IO;
using System.Text.Json;
using System.Windows;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;

namespace DocView.B15B18.GuiProof;

internal static partial class Program
{
    private static async Task CompletionDevicesAsync(Window owner)
    {
        phase = "WiaDeviceDiscovery";
        var process = new NativePrintProcess(Environment.ProcessPath!);
        await using var scanner = new IsolatedWiaScanner(process);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var devices = await scanner.ListAsync(deadline.Token);
        Require(devices.Count <= 128, "BoundedNativeWiaDiscovery");
        passed.Add("Actual isolated STA WIA enumeration/owned process normal exit/no acquisition");
        phase = "ScannerChooser";
        int reviews = 0;
        var model = new ScannerViewModel(scanner, (_, _) => { reviews++; return Task.CompletedTask; });
        var window = new ScannerWindow(model) { Owner = owner };
        await ShowAsync(window);
        await UntilAsync(() => !model.IsBusy && model.Status.Length > 0);
        Require(model.Devices.Count == devices.Count && model.Item is null, "ActualScannerChooserDiscovery");
        await ClickAsync(window, "B17.ScannerStart"); await UntilAsync(() => !model.IsBusy);
        Require(reviews == 0, "NoCaptureWithoutSelection");
        await CloseAsync(window, "B17.ScannerClose");
        passed.Add("Actual scanner chooser/selection refusal/normal close/drain");
        phase = "UdcDeviceInventory";
        var queues = await process.ExecuteAsync(new("list"), deadline.Token);
        Require(queues.Issue == DeliveryIssue.None, "NativePrinterDiscovery");
        using var udcRegistration = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"CLSID\{E81766E2-8035-4BC4-97DA-A4A4E584DBC9}");
        await File.WriteAllTextAsync(Path.Combine(root, "device-inventory.json"), JsonSerializer.Serialize(new
        {
            ScannerCount = devices.Count,
            UdcV6Registered = udcRegistration is not null,
            Pdf24QueueCount = queues.Printers?.Count(name => name.Contains("PDF24", StringComparison.OrdinalIgnoreCase)) ?? 0,
            HardwareCapturePerformed = false,
            PrintSubmissionPerformed = false,
            NativeDiscoverySucceeded = true,
            ScannerWindowClosed = !window.IsVisible
        }));
    }
}
