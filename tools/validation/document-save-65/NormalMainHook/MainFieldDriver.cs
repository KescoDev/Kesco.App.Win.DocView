using System.Collections;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed class MainFieldDriver(HookManifest manifest)
{
    private const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private readonly CancellationTokenSource lifetime=new(TimeSpan.FromMinutes(12));
    private void Record(string stage,object? facts=null)=>File.WriteAllText(Path.Combine(manifest.ReceiptDirectory,stage+".json"),JsonSerializer.Serialize(new{Stage=stage,manifest.EntryRoute,ProcessId=Environment.ProcessId,Facts=facts,AutoSave=false,SaveInvokedByHook=false,RootCUANavigation=true,FieldFillInProcess=true},HookManifest.Json));
    internal async Task RunAsync()
    {
        using(lifetime)
        {
            await Wait(()=>Windows().Any(window=>Id(window)=="DocView.MainWindow"));
            var main=Windows().Single(window=>Id(window)=="DocView.MainWindow");
            if(main.GetType().FullName!="DocView.Presentation.Wpf.MainWindow"||Hash(main.GetType().Assembly.Location)!=manifest.ExpectedWpfSha256||
                main.GetType().Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(value=>value.Key=="DocViewTiffBackend").Value!="Native")throw new InvalidDataException("Exact normal Native Main assembly required.");
            Record("waiting-for-root-cua-save-entry");
            await Wait(()=>Windows().Any(window=>Id(window)=="Save.New.Window"));
            var form=Windows().Single(window=>Id(window)=="Save.New.Window");
            if(form.Owner!=main||form.GetType().FullName!="DocView.Presentation.Wpf.DocumentSaveWindow")throw new InvalidDataException("Actual normal Main-owned Save.New form required.");
            var model=form.GetType().GetField("model",Instance)!.GetValue(form)!;
            await Wait(()=>form.IsEnabled&&Bool(model,"DefaultsLoaded")&&TypeId(model)==2&&Persons(model).Order().SequenceEqual(new[]{1,2})&&!Bool(model,"IsBusy"));
            RequireSource(main,model,allowPendingDiskPicker:true);await HookStandGuard.CheckAsync(manifest,lifetime.Token);
            if(Bool(model,"RequisitesAccepted"))throw new InvalidDataException("Root must start with actual requisite review; hook never invokes Accept.");
            if(!Bool(Get(model,"TypeOptions")!,"HasCustomName"))throw new InvalidDataException("Type2 must permit the explicitly required custom name.");
            Find<CheckBox>(form,"Save.New.CustomName").IsChecked=true;
            Find<TextBox>(form,"Save.New.Name").Text=manifest.CaseName;
            Find<CheckBox>(form,"Save.New.NoNumber").IsChecked=true;
            Find<DatePicker>(form,"Save.New.Date").SelectedDate=manifest.DocumentDate.ToDateTime(TimeOnly.MinValue);
            await Wait(()=>!Bool(model,"IsBusy")&&Find<TextBox>(form,"Save.New.Name").Text==manifest.CaseName);
            Record("requisite-fields-ready-for-root-accept",new{Type=TypeId(model),Persons=Persons(model),Name=manifest.CaseName,manifest.DocumentDate,NoNumber=true,ExpectedSourceSha256=manifest.InputSha256,SourceSelected=Bool(model,"HasSource")});
            await Wait(()=>Bool(model,"RequisitesAccepted")); // Root CUA alone clicks the first Accept.
            RequireSource(main,model,allowPendingDiskPicker:true);await HookStandGuard.CheckAsync(manifest,lifetime.Token);
            Find<TextBox>(form,"Save.New.Description").Text=manifest.CaseName;
            Find<RadioButton>(form,manifest.IsDiskPdf?"Save.New.Pdf":"Save.New.Tiff").IsChecked=true;
            Find<CheckBox>(form,"Save.New.Work").IsChecked=true;
            foreach(string suffix in new[]{"Open","Message","Template","Navigate"})Find<CheckBox>(form,"Save.New."+suffix).IsChecked=false;
            if(manifest.IsDiskPdf&&!Bool(model,"HasSource"))Record("waiting-for-root-os-file-picker-and-source-review",new{SourceProof="NOT_YET_SELECTED",ExpectedInput=manifest.InputPath});
            await Wait(()=>Bool(model,"HasSource")&&!Bool(model,"IsBusy")&&form.IsEnabled);
            Find<RadioButton>(form,manifest.IsDiskPdf?"Save.New.Pdf":"Save.New.Tiff").IsChecked=true;
            await Task.Delay(100,lifetime.Token);var sourceProof=RequireSource(main,model,allowPendingDiskPicker:false);
            var input=Get(model,"Input")!;var values=Get(input,"Values")!;
            var postSave=Get(model,"PostSave")??throw new InvalidDataException("Work-only follow-up choices unavailable.");
            var choices=Get(postSave,"Choices")!;
            if(TypeId(model)!=2||!Persons(model).Order().SequenceEqual(new[]{1,2})||Get(values,"Name")?.ToString()!=manifest.CaseName||
                Get(values,"Description")?.ToString()!=manifest.CaseName||!string.IsNullOrEmpty(Get(values,"Number")?.ToString())||Get(model,"Format")?.ToString()!=manifest.ExpectedFormat||
                Get(values,"Date")is not DateOnly actualDate||actualDate!=manifest.DocumentDate||!Bool(choices,"AddToWork")||Bool(choices,"OpenSaved")||Bool(choices,"SendMessage")||
                Bool(postSave,"OpenInNewWindow")||Bool(postSave,"RememberTemplate")||Bool(postSave,"CreateElectronicForm")||Bool(postSave,"CreateSlaveElectronicForm"))
                throw new InvalidDataException("Actual bound save input differs from the exact scanner fixture.");
            await HookStandGuard.CheckAsync(manifest,lifetime.Token);
            Record("ready-for-root-final-save",new{Type=2,Persons=new[]{1,2},Name=manifest.CaseName,Description=manifest.CaseName,Date=manifest.DocumentDate,WorkOnly=true,
                FinalSaveBy="RootCUAOnly",ActualNormalProgramMain=true,ExpectedInputPath=manifest.InputPath,SourceProof=sourceProof,Format=manifest.ExpectedFormat});
            await Wait(()=>Get(model,"Result") is not null||!form.IsVisible);
            var result=Get(model,"Result");
            if(result is null){Record("root-cancelled-without-observed-save-result");return;}
            Record("root-save-result-observed",new{OperationId=Get(result,"OperationId"),Outcome=Get(result,"Outcome")?.ToString(),Phase=Get(result,"Phase")?.ToString(),
                Backend=Get(result,"Backend")?.ToString(),Identities=Get(result,"Identities"),Required=Get(result,"Required")?.ToString(),Completed=Get(result,"Completed")?.ToString(),
                IsComplete=Get(result,"IsComplete"),SourceUnchanged=Hash(manifest.InputPath)==manifest.InputSha256});
        }
    }
    private object? RequireSource(Window main,object model,bool allowPendingDiskPicker)
    {
        if(!Hash(manifest.InputPath).Equals(manifest.InputSha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Approved input bytes changed.");
        if(!manifest.IsDiskPdf&&Find<TextBox>(main,"External.FilePath").Text!=manifest.InputPath)
            throw new InvalidDataException("Main must retain the exact root-selected external file path.");
        if(!Bool(model,"HasSource"))
        {
            if(manifest.IsDiskPdf&&allowPendingDiskPicker)return null;
            throw new InvalidDataException("The actual save form has not accepted a source.");
        }
        // Public source APIs intentionally expose opaque registration IDs, not source/private paths.
        // Read-only QA evidence links this actual form's accepted registration to its retained sealed descriptor.
        var picked=model.GetType().GetField("picked",Instance)!.GetValue(model)??throw new InvalidDataException("The actual form must hold a picked local source.");
        var selection=Get(Get(picked,"Registration")!,"Selection")!;var id=Get(selection,"Id");
        var native=main.GetType().GetField("nativeSave",Instance)!.GetValue(main)!;
        var retained=(IEnumerable)native.GetType().GetField("retainedLocalSources",Instance)!.GetValue(native)!;
        object? descriptor=null;
        foreach(var item in retained)
        {
            var registration=Get(item!,"Registration")!;
            if(Equals(Get(Get(registration,"Selection")!,"Id"),id))
            {descriptor=item!.GetType().GetField("descriptor",Instance)!.GetValue(item);break;}
        }
        if(descriptor is null||!string.Equals(Get(descriptor,"Sha256")?.ToString(),manifest.InputSha256,StringComparison.OrdinalIgnoreCase)||
            Convert.ToInt64(Get(descriptor,"Bytes"))!=new FileInfo(manifest.InputPath).Length||Get(descriptor,"Format")?.ToString()!=manifest.ExpectedFormat||Convert.ToInt32(Get(descriptor,"Pages"))<=0)
            throw new InvalidDataException("Actual selected registration does not match the approved original file's sealed bytes/format.");
        return new{Proof="ActualFormPickedRegistrationMatchedRetainedSealedDescriptor",Sha256=Get(descriptor,"Sha256"),Bytes=Get(descriptor,"Bytes"),Pages=Get(descriptor,"Pages"),Format=Get(descriptor,"Format"),PrivatePathRead=false,RegistrationConsumedByHook=false};
    }
    private async Task Wait(Func<bool> condition){while(!condition()){lifetime.Token.ThrowIfCancellationRequested();await Task.Delay(50,lifetime.Token);}}
    private static object? Get(object value,string property)=>value.GetType().GetProperty(property,Instance)?.GetValue(value);
    private static bool Bool(object value,string property)=>Get(value,property)is true;
    private static int TypeId(object model)=>Convert.ToInt32(Get(Get(Get(model,"Input")!,"Values")!,"TypeId"));
    private static int[] Persons(object model)=>((IEnumerable)Get(Get(model,"Input")!,"EditablePersonIds")!).Cast<object>().Select(Convert.ToInt32).ToArray();
    private static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
    private static string Id(DependencyObject value)=>AutomationProperties.GetAutomationId(value);
    private static IEnumerable<Window> Windows()=>System.Windows.Application.Current.Windows.Cast<Window>();
    private static T Find<T>(DependencyObject root,string id)where T:DependencyObject=>Visuals(root).OfType<T>().Single(value=>Id(value)==id);
    private static IEnumerable<DependencyObject> Visuals(DependencyObject root){yield return root;for(int index=0;index<VisualTreeHelper.GetChildrenCount(root);index++)foreach(var value in Visuals(VisualTreeHelper.GetChild(root,index)))yield return value;}
}
