using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using DocView.Application;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    // Same reviewed internal-window constructor approach as the existing UI-unification probe.
    // Only actual view constructors; no private state injection or synthetic visual replacements.
    private static async Task PreferenceWindows(Window owner, List<string> checks, CancellationToken token)
    {
        await using var model = new OperatorLanguageViewModel(new SimulatedOperatorLanguageStore(), NullLogger.Instance);
        await model.ReloadAsync();
        var scopeType = typeof(SqlErrorNotificationPresenter).Assembly.GetType("DocView.Presentation.Wpf.DesktopLanguagePresentation",true)!;
        using var scope = (IDisposable)Activator.CreateInstance(scopeType,BindingFlags.Instance|BindingFlags.NonPublic,null,[owner.Dispatcher,model],null)!;
        var baseline = WorkspaceDisplayPreferences.Default.Layout with { MessagePlacement=2,SubWindowMessagePlacement=1,LoadMessagesFirst=true,ShowWebPanel=true,ShowNoteBar=true };
        var current = baseline; int saves=0;
        Window Load() => View("DocumentLoadSettingsWindow",current,true,(Action<DocumentLoadSettingsDraft>)(draft=>{current=draft.Build(current);saves++;}));
        var cancel = Load(); cancel.Owner=owner; cancel.Show(); await Task.Delay(100,token);
        await Click(cancel,"Settings.Load.Defaults",token); await Click(cancel,"Settings.Load.Cancel",token);
        await Wait(()=>!cancel.IsVisible,token);
        if(current!=baseline || saves!=0) throw new InvalidOperationException("LoadCancelModifiedPreferences"); checks.Add("load_defaults_cancel_preserves_snapshot");
        var apply = Load(); apply.Owner=owner; apply.Show(); await Task.Delay(100,token);
        await Click(apply,"Settings.Load.Defaults",token); await Click(apply,"Settings.Load.Apply",token);
        await Wait(()=>!apply.IsVisible,token);
        if(saves!=1 || current.MessagePlacement!=0 || current.SubWindowMessagePlacement!=0 || current.LoadMessagesFirst || current.ShowWebPanel || current.ShowNoteBar)
            throw new InvalidOperationException("LoadDefaultsNotConfirmed"); checks.Add("load_defaults_apply_confirmed");
        foreach(var (code,title,name) in new[] { ("ru","Загрузка документов","Сообщения в главном окне"),
            ("en","Document loading","Messages in the main window"),("et","Dokumentide laadimine","Sõnumid peaaknas") })
        {
            if(!await model.SaveAsync(code)) throw new InvalidOperationException("DemoLanguageNotConfirmed");
            var window=Load(); window.Owner=owner; window.Show(); await Task.Delay(100,token);
            var root=AutomationElement.FromHandle(new WindowInteropHelper(window).Handle);
            var placement=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Settings.Load.MainPlacement"));
            if(window.Title!=title || placement.Current.Name!=name) throw new InvalidOperationException("LoadLocaleNotPresented");
            checks.Add("actual_load_window_locale_"+code); await Click(window,"Settings.Load.Cancel",token); await Wait(()=>!window.IsVisible,token);
        }
        await model.FaxSettings!.ReloadAsync();
        var fax=View("FaxSettingsWindow",model.FaxSettings);fax.Owner=owner;fax.Show();await Task.Delay(100,token);
        var faxRoot=AutomationElement.FromHandle(new WindowInteropHelper(fax).Handle);
        var change=faxRoot.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"Settings.Faxes.Incoming"));
        if(change is null) throw new InvalidOperationException("FaxUiControlMissing");
        await Task.Run(()=>((TogglePattern)change.GetCurrentPattern(TogglePattern.Pattern)).Toggle(),token);
        await Click(fax,"Settings.Faxes.Cancel",token);await Wait(()=>!fax.IsVisible,token);
        if(model.FaxSettings.Current?.IncomingUnsavedOnly != true) throw new InvalidOperationException("FaxCancelModifiedState");
        checks.Add("fax_actual_draft_cancel_preserves_state");
        owner.Dispatcher.VerifyAccess();
    }
    private static Window View(string name, params object?[] args) => (Window)Activator.CreateInstance(
        typeof(SqlErrorNotificationPresenter).Assembly.GetType("DocView.Presentation.Wpf."+name,true)!,BindingFlags.Instance|BindingFlags.NonPublic,null,args,null)!;
    private static async Task Click(Window window,string id,CancellationToken token)
    {
        var root=AutomationElement.FromHandle(new WindowInteropHelper(window).Handle);
        var element=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
        if(element is null) throw new InvalidOperationException("OwnedPreferenceControlMissing");
        await Task.Run(()=>((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke(),token);
    }
}
