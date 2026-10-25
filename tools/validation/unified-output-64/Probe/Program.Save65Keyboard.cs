using System.Windows;
using DocView.Application;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    private static async Task RunSave65ArchiveKeyboardAsync()
    {
        var type = Wpf.GetType("DocView.Presentation.Wpf.NativeSaveArchiveWindow", true)!;
        var choices = new NativeDocumentSaveArchive[] { new(1, 1, "fixture", "", "", false), new(2, 1, "fixture", "", "", false) };
        var chooser = (Window)Activator.CreateInstance(type, Instance, null, [choices], null)!;
        chooser.Title = "A65 archive Escape proof"; chooser.ShowInTaskbar = true;
        var pending = (Task)type.GetMethod("ShowAsync", Instance)!.Invoke(chooser, null)!;
        try
        {
            await Settle(chooser);
            Check(type.GetProperty("Selected", Instance)!.GetValue(chooser) is null, "Save65:Keyboard:ReadyForActualEscape");
            await pending.WaitAsync(TimeSpan.FromSeconds(90));
            Check(!chooser.IsVisible && type.GetProperty("Selected", Instance)!.GetValue(chooser) is null, "Save65:Keyboard:ActualEscapeClosesModelessArchiveChoiceWithoutSelection");
        }
        finally { await (Task)type.GetMethod("CloseOwnedAsync", Instance)!.Invoke(chooser, null)!; }
    }
}
