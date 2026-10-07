using System.IO;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;

namespace DocView.B15B18.GuiProof;

internal static partial class Program
{
    /// <summary>Only review-affected VM/window commands, under the existing finite supervisor and unchanged Guard.</summary>
    private static async Task ReviewFixesAsync(Window owner)
    {
        phase = "R1.Import";
        var folder = Path.Combine(root, "review-incoming"); Directory.CreateDirectory(folder);
        var filePath = Path.Combine(folder, "synthetic.tif"); await File.WriteAllBytesAsync(filePath, [1, 2, 3]);
        var source = new DocView.Infrastructure.DirectoryIncomingFileSource(folder, IncomingFolderKind.Scanner, Guid.NewGuid(), TimeSpan.FromMilliseconds(10));
        var importDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var consumer = new FakeSave { LoseReply = true };
        var acquisition = new AcquisitionViewModel(source, new(source, consumer, importDelivery), 7, AcquisitionMode.NewDocument, null, new SyntheticFeaturePreview());
        var incomingWindow = new IncomingFilesWindow(acquisition, importDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(incomingWindow);
        phase = "R1.InitialList";
        await UntilAsync(() => !acquisition.IsBusy && acquisition.Page is not null);
        Require(!Find<Button>(incomingWindow, "B17.Import").IsEnabled, "EmptyImportDisabled");
        Find<DataGrid>(incomingWindow, "B17.Files").SelectedItem = acquisition.Page!.Items[0];
        phase = "R1.FirstImport";
        await ClickAsync(incomingWindow, "B17.Import"); await UntilAsync(() => !acquisition.IsBusy && acquisition.ImportReceipt is not null);
        var captured = acquisition.CapturedImport;
        Require(acquisition.ImportReceipt!.State == DeliveryState.Unknown && consumer.Calls == 1, "ImportUnknownOneEffect");
        Require(!Find<Button>(incomingWindow, "B17.Import").IsEnabled && !Find<Button>(incomingWindow, "B17.NewImport").IsEnabled, "UnknownImportButtons");
        phase = "R1.Refresh";
        await ClickAsync(incomingWindow, "B17.Refresh"); await UntilAsync(() => !acquisition.IsBusy);
        Require(Find<DataGrid>(incomingWindow, "B17.Files").SelectedItems.Count == 0 && acquisition.Selected.IsEmpty, "ImportRefreshClearsBothSelections");
        Find<DataGrid>(incomingWindow, "B17.Files").SelectedItem = acquisition.Page!.Items[0];
        Require(acquisition.Selected.Length == 1, "ImportRefreshSelection");
        phase = "R1.Preview";
        await ClickAsync(incomingWindow, "B17.Preview"); await UntilAsync(() => !acquisition.IsBusy);
        Require(acquisition.Preview is not null, acquisition.Status switch
        {
            "Источник изменился. Обновите список." => "ImportPreviewSourceChanged",
            "Источник занят. Повторите после завершения записи." => "ImportPreviewBusy",
            _ => "ImportPreviewUnavailable"
        });
        Require(ReferenceEquals(captured, acquisition.CapturedImport) && !Find<Button>(incomingWindow, "B17.Import").IsEnabled, "RefreshPreviewKeepImportCapture");
        using (var releaseProbe = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Require(releaseProbe.Length == 3, "UnknownImportHoldReleased");
        phase = "R1.Reconcile";
        await ClickAsync(incomingWindow, "B17.Reconcile"); await UntilAsync(() => !acquisition.IsBusy && acquisition.ImportReceipt?.State == DeliveryState.Accepted);
        Require(consumer.Calls == 1 && !Find<Button>(incomingWindow, "B17.Import").IsEnabled && Find<Button>(incomingWindow, "B17.NewImport").IsEnabled, "AcceptedImportNoImplicitRepeat");
        await ClickAsync(incomingWindow, "B17.NewImport"); consumer.LoseReply = false;
        phase = "R1.ExplicitNewImport";
        await ClickAsync(incomingWindow, "B17.Import"); await UntilAsync(() => !acquisition.IsBusy && acquisition.ImportReceipt is not null);
        Require(consumer.Calls == 2 && acquisition.CapturedImport!.IntentId != captured!.IntentId && File.Exists(filePath), "ExplicitNewImport");
        using (var releaseProbe = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Require(releaseProbe.Length == 3, "AcceptedImportHoldReleased");
        passed.Add("R1 import lost reply/repeat blocked/refresh/reselection/preview/original recovery/explicit new action/holds released");
        await CloseAsync(incomingWindow, "B17.Close");

        phase = "R2.Print";
        var selection = Selection(OutputTransport.Print, paged: true);
        var request = new PrintRequest(Guid.NewGuid(), 7, "SIMULATOR", 0, PrintOrientation.Auto, PrintScale.Fit, new(0, 0, 0, 0), false, [], selection);
        var printProducer = new SimulatedPrintPreparation([.. selection.Items.Select(x => x.CapturedFacts)]);
        var printEndpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var printDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var printing = new PrintViewModel(new(printDelivery, printProducer, new SimulatedPrintAdapter(printEndpoint)), request);
        var printWindow = new PrintWindow(printing, printDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(printWindow);
        await ClickAsync(printWindow, "B16.Submit"); await UntilAsync(() => !printing.IsBusy && printing.Receipt is not null);
        Require(printing.Receipt!.State == DeliveryState.NotStarted && printEndpoint.Effects == 0 && Find<Button>(printWindow, "B16.Submit").IsEnabled, "PrintInvalidCorrectable");
        SetText(printWindow, "B16.Copies", "1"); SetText(printWindow, "B16.Printer", " ");
        await ClickAsync(printWindow, "B16.Submit"); await UntilAsync(() => !printing.IsBusy);
        Require(printing.Receipt.State == DeliveryState.NotStarted && printEndpoint.Effects == 0, "PrintEmptyPrinterNoEffect");
        SetText(printWindow, "B16.Printer", "SIMULATOR");
        await ClickAsync(printWindow, "B16.Submit"); await UntilAsync(() => !printing.IsBusy);
        Require(printing.Receipt.State == DeliveryState.Unknown && printEndpoint.Effects == 1 && printProducer.Held == 0, "PrintCorrectedOneEffect");
        Require(!Find<Button>(printWindow, "B16.Submit").IsEnabled && !Find<Button>(printWindow, "B16.Reprint").IsEnabled && !Find<TextBox>(printWindow, "B16.Copies").IsEnabled, "UnknownPrintButtons");
        await ClickAsync(printWindow, "B16.Reconcile"); await UntilAsync(() => !printing.IsBusy && printing.Receipt?.State == DeliveryState.Accepted);
        Require(!Find<Button>(printWindow, "B16.Submit").IsEnabled && Find<Button>(printWindow, "B16.Reprint").IsEnabled && printEndpoint.Effects == 1, "AcceptedPrintExplicitReprintOnly");
        await ClickAsync(printWindow, "B16.Reprint"); await ClickAsync(printWindow, "B16.Submit"); await UntilAsync(() => !printing.IsBusy);
        Require(printEndpoint.Effects == 2 && printProducer.Held == 0, "ExplicitReprintEffect");
        passed.Add("R2 print invalid copies/empty printer/correction/one submit/Unknown buttons/reconciliation/explicit Reprint");
        await CloseAsync(printWindow, "B16.Close");

        phase = "R2.Fax";
        var row = new FaxSummary(1, 1, FaxDirection.Outgoing, -1, false, false, false, DateTimeOffset.UnixEpoch,
            "Synthetic", "synthetic.tif", "Synthetic sender", "Synthetic recipient", Guid.NewGuid(), new(true, true, true, true, true));
        var faxEndpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var faxSource = new SimulatedFaxWorkspace(7, [row], faxEndpoint);
        var faxDelivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var fax = new FaxViewModel(new(faxSource, faxSource, faxDelivery), new(7, 1, FaxDirection.Outgoing, true), new(faxDelivery, faxSource, faxSource));
        var faxWindow = new FaxWindow(fax, faxDelivery.DisposeAsync) { Owner = owner }; await ShowAsync(faxWindow);
        await UntilAsync(() => !fax.IsBusy && fax.Page is not null); Find<DataGrid>(faxWindow, "B18.Rows").SelectedItem = fax.Page!.Items[0];
        await ClickAsync(faxWindow, "B18.Send"); await UntilAsync(() => !fax.IsBusy);
        Require(fax.SendReceipt?.State == DeliveryState.NotStarted && faxEndpoint.Effects == 0 && Find<TextBox>(faxWindow, "B18.Number").IsEnabled, "FaxInvalidCorrectable");
        SetText(faxWindow, "B18.Number", "SIMULATOR"); await ClickAsync(faxWindow, "B18.Send"); await UntilAsync(() => !fax.IsBusy);
        Require(fax.SendReceipt?.State == DeliveryState.NotStarted && fax.SendReceipt.Issue == DeliveryIssue.Denied && faxSource.Held == 0, "FaxPreparationRefusalCorrectable");
        faxSource.FileAvailable = true; await ClickAsync(faxWindow, "B18.Send"); await UntilAsync(() => !fax.IsBusy);
        Require(fax.SendReceipt?.State == DeliveryState.Unknown && faxEndpoint.Effects == 1 && faxSource.Held == 0 && !Find<Button>(faxWindow, "B18.Send").IsEnabled, "FaxCorrectedOneEffect");
        await ClickAsync(faxWindow, "B18.Refresh"); await UntilAsync(() => !fax.IsBusy);
        Require(Find<DataGrid>(faxWindow, "B18.Rows").SelectedItems.Count == 0 && fax.Selected is null, "FaxRefreshClearsBothSelections");
        Find<DataGrid>(faxWindow, "B18.Rows").SelectedItem = fax.Page!.Items[0];
        Require(!Find<Button>(faxWindow, "B18.Send").IsEnabled && Find<Button>(faxWindow, "B18.Reconcile").IsEnabled, "FaxRefreshKeepsUnknown");
        await ClickAsync(faxWindow, "B18.Reconcile"); await UntilAsync(() => !fax.IsBusy && fax.SendReceipt?.State == DeliveryState.Accepted);
        Require(faxEndpoint.Effects == 1 && !Find<Button>(faxWindow, "B18.Send").IsEnabled && faxSource.Held == 0, "FaxAcceptedNoRedial");
        passed.Add("R2 fax empty number/preparation denial/correction/one send/refresh keeps capture/reconcile/no redial");
        await CloseAsync(faxWindow, "B18.Close"); Require(windows.All(x => !x.IsVisible), "ActualWindowClose");
    }
}
