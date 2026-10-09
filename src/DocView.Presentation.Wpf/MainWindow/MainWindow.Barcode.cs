using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private readonly BarcodeKeySequence barcodeInput = new();
    private Task barcodeOperation = Task.CompletedTask;
    private bool barcodeAttached;
    private void AttachBarcodeInput()
    {
        if (barcodeAttached) return; barcodeAttached = true;
        PreviewKeyUp += BarcodeKeyUp; Deactivated += ResetBarcodeInput;
    }
    private void ResetBarcodeInput(object? sender, EventArgs args) => barcodeInput.Reset();
    private void DetachBarcodeInput()
    { PreviewKeyUp -= BarcodeKeyUp; Deactivated -= ResetBarcodeInput; barcodeAttached = false; barcodeInput.Reset(); }
    private void BarcodeKeyUp(object sender, KeyEventArgs args)
    {
        if (closing || !IsActive || !displayReady || !display.Current.Layout.CatchBarcode ||
            Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBox or PasswordBox or ComboBox ||
            workWindow is not null || catalogDialog is not null || !barcodeOperation.IsCompleted || !CanOpenSearch)
        { barcodeInput.Reset(); return; }
        char key = args.Key switch
        { Key.OemPeriod => '.', Key.Enter => '\r', >= Key.D0 and <= Key.D9 => (char)('0' + (args.Key-Key.D0)),
          >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (args.Key-Key.NumPad0)), _ => '\0' };
        if (barcodeInput.Accept(key,out int id)) barcodeOperation = RunAsync(()=>OpenBarcodeAsync(id));
    }
    private async Task OpenBarcodeAsync(int id)
    {
        if (language?.WorkflowSettings?.Current is not { } preferences || OwnEmployeeId is not { } employee || !CanOpenSearch) return;
        if (preferences.BarcodeMultipleDocuments)
        { await OpenSourceSearchAsync($"<Options><Option name=\"КодДокумента\" value=\"{id.ToString(CultureInfo.InvariantCulture)}\" /></Options>",remember:false); return; }
        searchActionBusy=true;
        var operation = searchFactory!(); workViewModel = operation; operation.SetEditorOperator(employee); UpdateState();
        try
        {
            await operation.SearchAsync(id.ToString(CultureInfo.InvariantCulture),FoundSearchMode.Replace);
            if (closing || operation.Receipt is null) return;
            await workspace.ShowFoundAsync(employee);
            if (!closing && workspace.Documents.FirstOrDefault() is { } row) await workspace.SelectDocumentsAsync([row]);
        }
        finally { await operation.DisposeAsync(); if(ReferenceEquals(workViewModel,operation)) workViewModel=null; searchActionBusy=false;UpdateState(); }
    }
}
