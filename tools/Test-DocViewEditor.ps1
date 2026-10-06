<#
.SYNOPSIS
Supervised B12 inline PDF/TIFF editor, undo/redo, dirty leave and dialog cancellation.
.DESCRIPTION
Uses only the guarded local synthetic Developer Edition database/archive; no DDL or schema checks.
Records semantic navigation, realized thumbnails, source hashes and actual native-worker shutdown.
The window may perform normal authorized read-mark behavior. Production data and cold-disk performance are not tested.
#>
[CmdletBinding()]
param([string]$ArtifactDirectory=(Join-Path $env:TEMP ('docview-editor-ui-'+[guid]::NewGuid().ToString('N'))),[switch]$ScenarioWorker,
    [switch]$ViewsOnly=($env:DOCVIEW_TEST_EDITOR_VIEWS_ONLY -eq '1'))
$ErrorActionPreference='Stop'
if(-not $ScenarioWorker){
    $previous=[Environment]::GetEnvironmentVariable('DOCVIEW_TEST_EDITOR_VIEWS_ONLY','Process')
    try{$env:DOCVIEW_TEST_EDITOR_VIEWS_ONLY=if($ViewsOnly){'1'}else{'0'};& "$PSScriptRoot\Invoke-DocViewUiScenario.ps1" -ScriptPath $PSCommandPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds 480 -StepTimeoutSeconds 70}
    finally{[Environment]::SetEnvironmentVariable('DOCVIEW_TEST_EDITOR_VIEWS_ONLY',$previous,'Process')}
    return
}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class DocViewEditorPopupProbe {
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    private delegate bool Callback(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Callback callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int maximum);
    public static long Picker(int owner) {
        long found=0;bool ambiguous=false;
        EnumWindows((window, parameter) => {
            uint pid; GetWindowThreadProcessId(window, out pid);
            if(pid!=(uint)owner || !IsWindowVisible(window)) return true;
            var text=new System.Text.StringBuilder(256);GetWindowText(window,text,text.Capacity);
            if(text.ToString()=="Добавить страницы из файла") { if(found!=0) ambiguous=true; else found=window.ToInt64(); }
            return true;
        },IntPtr.Zero);
        if(ambiguous) throw new InvalidOperationException("Ambiguous owned picker");
        return found;
    }
    public static bool IsVisibleOwned(long window, int owner) {
        uint actual; GetWindowThreadProcessId(new IntPtr(window), out actual);
        return actual == (uint)owner && IsWindowVisible(new IntPtr(window));
    }
}
'@
. "$PSScriptRoot\Write-DocViewUiScenarioState.ps1"
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$script:version=0;$script:handle=0;$process=$null;$children=[Collections.Generic.List[Diagnostics.Process]]::new();$checks=[Collections.Generic.List[string]]::new()
function Step([string]$Action){$script:version++;Write-Host "GUI editor B12: $Action";Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$script:version;LastAction=$Action;ExpectedState=$Action;WindowHandle=$script:handle})}
function InWindow([long]$Window,[string]$Id){
    $scope=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Window)
    $matches=$scope.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    foreach($match in $matches){$current=$match;for($depth=0;$current -and $depth -lt 64;$depth++){
        if($current.Equals($scope)){return $match}
        if($current.Current.ControlType -eq [Windows.Automation.ControlType]::Window){break}
        $current=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($current)
    }}
    return $null
}
function Find([string]$Id){InWindow $handle $Id}
function Wait([scriptblock]$Condition,[string]$Expected,[int]$DeadlineSeconds=30){Step $Expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if(& $Condition){return};if($process -and $process.HasExited){throw 'Application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $Expected}
function Act([string]$Action,[string]$Id,[long]$Window=$script:handle){Step "$Action $Id";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action $Action -ProcessId $process.Id -WindowHandle $Window -AutomationId $Id -TimeoutSeconds 8}
function Text([string]$Value){Step "set page $Value";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Preview.PageNumber' -Text $Value -TimeoutSeconds 8;Act 'invoke' 'Preview.Go'}
function Snapshot([string]$Name){Step "checkpoint $Name";$null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5}
function CaptureWorkers{
    Step 'capture owned native decoder identities';foreach($row in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($row.Name -eq 'DocView.Imaging.Worker.exe'){$child=[Diagnostics.Process]::GetProcessById([int]$row.ProcessId);$null=$child.Handle;$children.Add($child)}
    }
}
try{
    Step 'verify local synthetic stand and bounded fixture metadata'
    $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;Application Name=DocView.NativeGui')
    try{
        $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=10
        $command.CommandText="SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%' AND (SELECT COUNT(*) FROM dbo.Документы)=140 AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%') THEN 1 ELSE 0 END"
        $null=$command.Parameters.AddWithValue('@Machine',$env:COMPUTERNAME);if([int]$command.ExecuteScalar() -ne 1){throw 'Expected the local synthetic Developer Edition stand'}
        $command.Parameters.Clear();$command.CommandText="SELECT d.НомерДокумента,w.КодДокументаВРаботе,i.КодИзображенияДокумента,RTRIM(i.ТипИзображения) AS Format,i.Страниц AS Pages,i.Размер AS Bytes,a.ЛокальныйПуть AS Root FROM dbo.vwДокументы d JOIN dbo.vwДокументыВРаботе w ON w.КодДокумента=d.КодДокумента JOIN dbo.vwИзображенияДокументов i ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного JOIN dbo.АрхивыИзображений_ИзображенияДокументов copies ON copies.КодИзображенияДокумента=i.КодИзображенияДокумента JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений=copies.КодАрхиваИзображений WHERE d.НомерДокумента IN('DV-TEST-119','DV-TEST-124','DV-TEST-125') AND w.КодСотрудника=(SELECT КодСотрудника FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID()) AND w.КодПапкиДокументов IS NULL AND a.АрхивИзображений='DOCVIEW-TEST-v1'"
        $table=[Data.DataTable]::new();$table.Load($command.ExecuteReader());if($table.Rows.Count -ne 3){throw 'Expected three unique visible synthetic renditions'}
        $fixtures=@{};foreach($row in $table.Rows){
            $archive=[IO.Path]::GetFullPath([string]$row.Root).TrimEnd('\')+'\';$expectedArchive=[IO.Path]::GetFullPath('C:\docView_migration\TestArchive\v1').TrimEnd('\')+'\'
            if($archive -ne $expectedArchive){throw 'Unexpected synthetic archive root'}
            $image=[int]$row.КодИзображенияДокумента;$extension=if($row.Format -eq 'TIF'){'.tif'}elseif($row.Format -eq 'PDF'){'.pdf'}else{throw 'Unsupported fixture format'}
            $path=Join-Path $archive (('{0:D4}\{1:D8}' -f [int][Math]::Floor($image/10000),$image)+$extension)
            if((Get-Item -LiteralPath $path).Length -ne [long]$row.Bytes){throw 'Synthetic bytes do not match metadata'}
            $fixtures[[string]$row.НомерДокумента]=[pscustomobject]@{WorkId=[int]$row.КодДокументаВРаботе;Path=$path;Hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash;Pages=[int]$row.Pages;Bytes=[long]$row.Bytes}
        }
        if($fixtures['DV-TEST-119'].Pages -ne 200 -or $fixtures['DV-TEST-119'].Bytes -lt 100000000){throw 'Expected compressed 100 MB/200 pages'}
    }finally{$connection.Dispose()}
    $exe=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $info=[Diagnostics.ProcessStartInfo]::new($exe);$info.UseShellExecute=$false;$info.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$info.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost';$info.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$info.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs';$info.EnvironmentVariables['DOCVIEW_LOG_LEVEL']='Debug'
    $info.EnvironmentVariables['DOCVIEW_FULL_PAGE_CACHE_ENABLED']='false'
    $process=[Diagnostics.Process]::Start($info);$null=$process.Handle
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned SQL-backed window created' 60
    $script:handle=[long]$process.MainWindowHandle;$root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle)
    $pdfId='Document.'+$fixtures['DV-TEST-125'].WorkId;$stressId='Document.'+$fixtures['DV-TEST-119'].WorkId;$colorId='Document.'+$fixtures['DV-TEST-124'].WorkId
    Step ('expected synthetic work rows '+$pdfId+', '+$stressId+', '+$colorId)
    try{Wait {$null -ne (Find $pdfId) -and (Find $pdfId).Current.IsEnabled} 'authorized SQL work page ready' 60}catch{
        $initialFailure=$_
        try{$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'initial-ui.json') $inspection}catch{}
        throw $initialFailure
    }
    function Dialog([string]$Id){
        $windows=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
        foreach($window in $windows){if($window.Current.AutomationId -eq $Id){return $window}}
        return [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$handle).FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    }
    function DialogAction([string]$WindowId,[string]$ControlId){
        Wait {$null -ne (Dialog $WindowId)} ('dialog '+$WindowId)
        $dialog=Dialog $WindowId;$dialogHandle=[long]$dialog.Current.NativeWindowHandle
        if($dialogHandle -eq 0){throw 'Owned dialog handle missing'}
        Step ('dialog action '+$ControlId)
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $dialogHandle -AutomationId $ControlId -TimeoutSeconds 8
        Wait {$null -eq (Dialog $WindowId)} ('actual closure '+$WindowId)
    }
    function Editable{
        Wait {$null -ne (Find 'Editor.RotateRight') -and (Find 'Editor.RotateRight').Current.IsEnabled} 'editor command state ready' 40
    }
    function OpenEditorMenu([string]$Kind='Page',[long]$Window=$script:handle){
        $target=if($Kind -eq 'Page'){'Editor.Page'}else{'Editor.Thumbnails'}
        $menuId=if($Kind -eq 'Page'){'Editor.PageMenu'}else{'Editor.ThumbnailMenu'}
        Step ('open legacy '+$Kind+' context menu')
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $Window -AutomationId $target -Key SHIFT+F10 -TimeoutSeconds 8
        Wait {$null -ne (Dialog $menuId)} ('actual '+$Kind+' menu opened')
        $script:editorMenu=Dialog $menuId
        $popup=$script:editorMenu;$script:editorMenuHandle=0
        for($depth=0;$popup -and $depth -lt 32;$depth++){
            $candidate=[long]$popup.Current.NativeWindowHandle
            if($candidate -ne 0){$script:editorMenuHandle=$candidate;break}
            $popup=[Windows.Automation.TreeWalker]::RawViewWalker.GetParent($popup)
        }
        if($script:editorMenuHandle -eq 0 -or $script:editorMenuHandle -eq $Window -or
            -not [DocViewEditorPopupProbe]::IsVisibleOwned($script:editorMenuHandle,$process.Id)){
            throw 'Expected a distinct visible popup owned by the editor process'
        }
    }
    function MenuItem([string]$Id){
        if(-not $script:editorMenu){throw 'Open the actual editor menu before querying its actions'}
        return $script:editorMenu.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
    }
    function WaitEditorMenuClosed([string]$Expected){
        # A destroyed WPF popup can stall a UIA tree traversal. Verify its captured HWND
        # became hidden/destroyed instead; do not query a disposed peer or force closure.
        Wait {-not [DocViewEditorPopupProbe]::IsVisibleOwned($script:editorMenuHandle,$process.Id)} $Expected
        $script:editorMenu=$null;$script:editorMenuHandle=0
    }
    function DismissEditorMenu([long]$Window=$script:handle){
        Step 'dismiss actual editor context menu'
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $Window -Key ESC -TimeoutSeconds 8
        WaitEditorMenuClosed 'editor context menu closed'
    }
    function MenuAction([string]$Id,[string]$Kind='Page',[long]$Window=$script:handle){
        OpenEditorMenu $Kind $Window
        Wait {$null -ne (MenuItem $Id) -and (MenuItem $Id).Current.IsEnabled} ('enabled context action '+$Id)
        Step ('invoke actual legacy context action '+$Id)
        # The independent scenario supervisor also bounds a blocked UIA provider invocation.
        (MenuItem $Id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        WaitEditorMenuClosed 'invoked context menu actually closed'
    }
    function EditorLayout([long]$Window,[string]$Name){
        Step 'verify compact legacy editor composition'
        $status=(InWindow $Window 'Editor.Status').Current
        if($status.Name -match 'В PDF при выборе|При выборе TIFF' -or -not [string]::IsNullOrEmpty($status.HelpText)){throw 'Editor status contains a long conversion paragraph or tooltip'}
        foreach($removed in @('Editor.Go','Editor.Apply.All','Editor.Apply.Selected','Editor.ZoomPercent','Editor.Prepare')){
            if($null -ne (InWindow $Window $removed)){throw ('Non-legacy toolbar control remains: '+$removed)}
        }
        foreach($setting in @('Editor.Format','Editor.Color')){
            if(-not [string]::IsNullOrEmpty((InWindow $Window $setting).Current.HelpText)){throw 'Unexpected conversion tooltip'}
        }
        $ranges=(InWindow $Window 'Editor.PageRanges').Current.BoundingRectangle
        if($ranges.Left -lt (InWindow $Window 'Editor.FlipVertical').Current.BoundingRectangle.Right -or $ranges.Right -gt (InWindow $Window 'Editor.Fragment').Current.BoundingRectangle.Left){throw 'Legacy range field order violated'}
        if($null -ne (InWindow $Window 'Editor.Actions') -or $null -ne (InWindow $Window 'Editor.Actions.Toggle')){throw 'Non-legacy bottom action panel remains'}
        $output=(InWindow $Window 'Editor.OutputToolbar').Current.BoundingRectangle
        $tools=(InWindow $Window 'Editor.ViewToolbar').Current.BoundingRectangle
        $lane=(InWindow $Window 'Editor.Thumbnails').Current.BoundingRectangle
        $pageBounds=(InWindow $Window 'Editor.PageScroll').Current.BoundingRectangle
        if($output.Height -gt 65 -or $tools.Height -gt 65 -or $tools.Top -lt $output.Bottom -or $pageBounds.Top -lt $tools.Bottom -or $lane.Right -ge $pageBounds.Left -or $pageBounds.Height -lt 300){throw 'Legacy editor toolbar/lane/page composition violated'}
        foreach($id in @('Editor.Undo','Editor.Redo','Editor.RotateLeft','Editor.RotateRight','Editor.FlipHorizontal','Editor.FlipVertical','Editor.Fragment')){
            if($null -eq (InWindow $Window ('Icon.'+$id))){throw ('Missing original editor artwork '+$id)}
            if((InWindow $Window $id).Current.BoundingRectangle.Width -gt 45){throw ('Editor toolbar button expanded into a text block '+$id)}
        }
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $Window -OutputPath (Join-Path $ArtifactDirectory ($Name+'.png')) -TimeoutSeconds 5
        $checks.Add($Name+'-compact-legacy-composition')
    }
    function PageMouse([string]$Action,[int]$X,[int]$Y,[int]$EndX=0,[int]$EndY=0){
        $bounds=(Find 'Editor.PageScroll').Current.BoundingRectangle;$window=$root.Current.BoundingRectangle
        if($bounds.Width -lt 260 -or $bounds.Height -lt 200){throw 'Editor viewport too small for the bounded note gesture'}
        Step ('coordinate fallback on owned editor viewport: '+$Action)
        $args=@{Action=$Action;ProcessId=$process.Id;WindowHandle=$handle;X=[int]($bounds.Left-$window.Left+$X);Y=[int]($bounds.Top-$window.Top+$Y);TimeoutSeconds=8}
        if($Action -eq 'drag'){$args.EndX=[int]($bounds.Left-$window.Left+$EndX);$args.EndY=[int]($bounds.Top-$window.Top+$EndY)}
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" @args
    }
    function AnnotationText([string]$Value){
        Wait {$null -ne (Dialog 'Editor.Annotation.Window')} 'annotation dialog actually opened'
        $dialog=Dialog 'Editor.Annotation.Window';$dialogHandle=[long]$dialog.Current.NativeWindowHandle
        Step 'set synthetic annotation text'
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $dialogHandle -AutomationId 'Editor.Annotation.Text' -Text $Value -TimeoutSeconds 8
    }
    function SelectFragmentMode{
        if((Find 'Editor.Fragment').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne [Windows.Automation.ToggleState]::On){Act 'toggle' 'Editor.Fragment'}
    }
    function GoEditorPage([long]$Window=$script:handle){
        Step 'confirm page number with legacy Enter'
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $Window -AutomationId 'Editor.PageNumber' -Key ENTER -TimeoutSeconds 8
    }
    function FragmentScenario([string]$Format){
        SelectFragmentMode;PageMouse 'drag' 220 150 40 40
        OpenEditorMenu;Wait {(MenuItem 'Editor.Menu.Crop').Current.IsEnabled} ($Format+' reverse fragment enables crop');DismissEditorMenu
        if((Find 'Editor.Undo').Current.IsEnabled){throw 'Transient fragment changed the clean graph'}
        Step 'Escape cancels fragment without clearing the inline document'
        $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -Key ESC -TimeoutSeconds 8
        Editable;OpenEditorMenu
        Wait {-not (MenuItem 'Editor.Menu.Crop').Current.IsEnabled} ($Format+' Escape clears only fragment');DismissEditorMenu
        if((Find 'Editor.Undo').Current.IsEnabled){throw 'Fragment cancellation created history'}
        PageMouse 'drag' 220 150 40 40;Snapshot ($Format+'-reverse-fragment')
        MenuAction 'Editor.Menu.Crop';Wait {(Find 'Editor.Undo').Current.IsEnabled} ($Format+' crop entered history');Editable
        Snapshot ($Format+'-cropped')
        Act 'invoke' 'Editor.Undo';Wait {-not (Find 'Editor.Undo').Current.IsEnabled -and (Find 'Editor.Redo').Current.IsEnabled} ($Format+' crop undo returns clean graph');Editable
        Act 'invoke' 'Editor.Redo';Wait {(Find 'Editor.Undo').Current.IsEnabled} ($Format+' crop redo');Editable
        Act 'invoke' 'Editor.Undo';Wait {-not (Find 'Editor.Undo').Current.IsEnabled} ($Format+' crop final undo');Editable
        $checks.Add($Format+'-context-menu-reverse-fragment-escape-crop-undo-redo')
    }
    function NoteScenario([string]$Format){
        SelectFragmentMode;PageMouse 'drag' 40 40 220 150
        MenuAction 'Editor.Menu.Create.Note'
        AnnotationText 'B12 synthetic note';DialogAction 'Editor.Annotation.Window' 'Editor.Annotation.OK';Editable
        Wait {(Find 'Editor.Undo').Current.IsEnabled} ($Format+' note entered shared history')
        PageMouse 'click' 110 90
        MenuAction 'Editor.Menu.Annotation.Edit';AnnotationText 'B12 edited note';DialogAction 'Editor.Annotation.Window' 'Editor.Annotation.OK';Editable
        Snapshot ($Format+'-note-edited')
        MenuAction 'Editor.Menu.Annotation.Groups';DialogAction 'Editor.Groups.Window' 'Editor.Groups.Cancel';Editable
        PageMouse 'click' 110 90;MenuAction 'Editor.Menu.Annotation.Delete';Editable
        OpenEditorMenu
        if((MenuItem 'Editor.Menu.Annotation.Delete').Current.IsEnabled){throw 'Deleted note remains selected for deletion'}
        DismissEditorMenu
        Act 'invoke' 'Editor.Undo';Editable;PageMouse 'click' 110 90
        MenuAction 'Editor.Menu.Annotation.Edit'
        Wait {$null -ne (Dialog 'Editor.Annotation.Window')} 'restored note dialog opened'
        $noteText=(Dialog 'Editor.Annotation.Window').FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'Editor.Annotation.Text'))
        $currentText=$noteText.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
        if($currentText.Current.Value -ne 'B12 edited note'){throw 'Undo failed to retain edited note text'}
        DialogAction 'Editor.Annotation.Window' 'Editor.Annotation.Cancel';Editable
        Act 'invoke' 'Editor.Undo';Editable;Act 'invoke' 'Editor.Undo';Editable
        $checks.Add($Format+'-context-note-create-edit-delete-undo-and-dialog-closure')
    }
    if(-not $ViewsOnly){
    Act 'select' $pdfId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'native PDF selected'
    Wait {(Find 'Preview.Edit').Current.IsEnabled} 'PDF edit admission'
    Act 'invoke' 'Preview.Edit';Editable;EditorLayout $handle 'inline-pdf-clean';$checks.Add('main-inline-editor-created')
    if((Find 'Editor.Undo').Current.IsEnabled){throw 'Clean editor unexpectedly has undo'}
    FragmentScenario 'pdf'
    Act 'invoke' 'Editor.RotateRight';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'physical rotation recorded'
    Editable;Snapshot 'inline-pdf-rotated'
    Act 'invoke' 'Editor.Undo';Wait {(Find 'Editor.Redo').Current.IsEnabled -and -not (Find 'Editor.Undo').Current.IsEnabled} 'rotation undone to clean checkpoint'
    Act 'invoke' 'Editor.Redo';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'rotation redo';Editable
    Act 'invoke' 'Editor.ReturnToPreview';DialogAction 'Editor.Draft.Window' 'Editor.Draft.Cancel'
    Editable;if($null -eq (Find 'Editor.ReturnToPreview')){throw 'Cancel discarded the inline editor'};$checks.Add('dirty-leave-cancel-retains-editor')
    NoteScenario 'pdf'
    Act 'invoke' 'Editor.Apply';DialogAction 'Editor.Apply.Window' 'Editor.Apply.Cancel';Editable;$checks.Add('output-options-cancel-closes-dialog')
    Act 'invoke' 'Editor.ReturnToPreview';DialogAction 'Editor.Draft.Window' 'Editor.Draft.Discard'
    Wait {$null -eq (Find 'Editor.ReturnToPreview') -and (Find 'Preview.Edit').Current.IsEnabled} 'discard returns to preview'
    Snapshot 'inline-pdf-discarded';$checks.Add('dirty-discard-drains-editor')
    Act 'select' $colorId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'native TIFF selected'
    Wait {(Find 'Preview.Edit').Current.IsEnabled} 'TIFF edit admission';Act 'invoke' 'Preview.Edit';Editable
    FragmentScenario 'tiff'
    NoteScenario 'tiff'
    Wait {-not (Find 'Editor.Undo').Current.IsEnabled} 'TIFF notes undone to clean checkpoint'
    Act 'invoke' 'Editor.FlipHorizontal';Wait {(Find 'Editor.Undo').Current.IsEnabled} 'TIFF physical flip';Editable
    Act 'invoke' 'Editor.Next';Editable
    MenuAction 'Editor.Menu.Delete' 'Thumbnail';Editable
    Snapshot 'inline-tiff-deleted-page';$checks.Add('tiff-edit-navigation-delete')
    Act 'invoke' 'Editor.Undo';Editable;Act 'invoke' 'Editor.Undo';Editable
    Wait {-not (Find 'Editor.Undo').Current.IsEnabled} 'TIFF edits undone to clean checkpoint'
    Act 'invoke' 'Editor.ReturnToPreview';Wait {$null -eq (Find 'Editor.ReturnToPreview') -and (Find 'Preview.Edit').Current.IsEnabled} 'clean editor leave without prompt'
    $stressWatch=[Diagnostics.Stopwatch]::StartNew()
    Act 'select' $stressId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 200'} 'compressed 100 MB TIFF selected'
    Wait {(Find 'Preview.Edit').Current.IsEnabled} 'large TIFF edit admission';Act 'invoke' 'Preview.Edit';Editable
    function EditorPixels([int]$PageNumber){
        $lane=Find 'Editor.Thumbnails';if($null -eq $lane){return $false}
        return @($lane.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)|Where-Object{$_.Current.Name -eq ('Миниатюра страницы '+$PageNumber+' загружена')}).Count -gt 0
    }
    Wait {EditorPixels 1} 'large editor first-page pixels and thumbnail ready' 50
    $openMs=$stressWatch.ElapsedMilliseconds;$lane=Find 'Editor.Thumbnails'
    $realized=@($lane.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)|Where-Object{$_.Current.AutomationId -match '^Editor\.Thumbnail\.'})
    if($realized.Count -lt 1 -or $realized.Count -gt 32){throw 'Large editor must realize only bounded visible thumbnail rows'}
    $stressWatch.Restart();Step 'direct editor jump to page 200'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Editor.PageNumber' -Text '200' -TimeoutSeconds 8
    GoEditorPage;Wait {-not (Find 'Editor.Next').Current.IsEnabled -and (EditorPixels 200)} 'large editor last-page pixels ready' 50
    $jumpMs=$stressWatch.ElapsedMilliseconds;Snapshot 'large-editor-page-200';CaptureWorkers;$process.Refresh()
    Step 'measure idle CPU and actual UIA range input roundtrip'
    $cpuBefore=$process.TotalProcessorTime.TotalMilliseconds;$idleWatch=[Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Milliseconds 5000
    $process.Refresh();$idleCpuMs=$process.TotalProcessorTime.TotalMilliseconds-$cpuBefore;$idleWindowMs=$idleWatch.ElapsedMilliseconds
    $rangeBox=Find 'Editor.PageRanges';$rangePattern=$rangeBox.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $originalRange=$rangePattern.Current.Value;$inputSamples=[Collections.Generic.List[double]]::new()
    try{foreach($value in @('1','2','1-3','10','200','1','1-200','2','1','200')){
        $inputWatch=[Diagnostics.Stopwatch]::StartNew();$rangePattern.SetValue($value)
        if($rangePattern.Current.Value -ne $value){throw 'Editor range input was not acknowledged'}
        $inputSamples.Add($inputWatch.Elapsed.TotalMilliseconds)
    }}finally{$rangePattern.SetValue($originalRange)}
    $sortedInputs=@($inputSamples | Sort-Object);$inputP95Ms=$sortedInputs[[int][Math]::Ceiling($sortedInputs.Count*0.95)-1]
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'editor-responsiveness.json') ([pscustomobject]@{IdleWindowMs=$idleWindowMs;IdleUiCpuMs=$idleCpuMs;InputSamplesMs=$inputSamples;InputP95Ms=$inputP95Ms;InputMeasuredThroughUIA=$true;PhysicalKeyboardLatencyMeasured=$false;ColdDisk=$false})
    $checks.Add('large-editor-idle-cpu-and-acknowledged-range-input-measured')
    $memory=@(foreach($child in $children){if(-not $child.HasExited){$child.Refresh();[pscustomobject]@{ProcessId=$child.Id;WorkingSetBytes=$child.WorkingSet64;PeakWorkingSetBytes=$child.PeakWorkingSet64}}})
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'editor-performance.json') ([pscustomobject]@{CompressedBytes=$fixtures['DV-TEST-119'].Bytes;Pages=200;OpenWorkflowMs=$openMs;JumpWorkflowMs=$jumpMs;TimingIncludesAutomation=$true;ColdDisk=$false;RealizedThumbnailRows=$realized.Count;FullPageCacheEnabled=$false;UiWorkingSetBytes=$process.WorkingSet64;UiPeakWorkingSetBytes=$process.PeakWorkingSet64;Workers=$memory})
    $checks.Add('large-editor-lazy-200-pages-and-last-page-pixels')
    Act 'invoke' 'Editor.ReturnToPreview';Wait {$null -eq (Find 'Editor.ReturnToPreview') -and (Find 'Preview.Edit').Current.IsEnabled} 'large editor clean leave'
    }
    Act 'select' $pdfId;Wait {(Find 'Preview.Status').Current.Name -match '^Страница 1 из 3'} 'PDF restored before standalone editor scenario'
    Step 'open owned document window through Ctrl+W'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Archive.Documents' -Key 'CTRL+W' -TimeoutSeconds 8
    Wait {$null -ne (Dialog 'Document.Window')} 'owned document window created'
    $documentHandle=[long](Dialog 'Document.Window').Current.NativeWindowHandle
    Wait {(InWindow $documentHandle 'Preview.Edit').Current.IsEnabled} 'independent preview admits editing'
    Act 'invoke' 'Preview.Edit' $documentHandle;Wait {$null -ne (Dialog 'Editor.Window')} 'standalone editor actually opened'
    $editorHandle=[long](Dialog 'Editor.Window').Current.NativeWindowHandle
    Wait {(InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'standalone editor ready'
    Act 'invoke' 'Editor.RotateRight' $editorHandle;Wait {(InWindow $editorHandle 'Editor.Undo').Current.IsEnabled} 'standalone physical action recorded'
    Act 'invoke' 'Preview.Edit';Wait {$null -ne (Find 'Editor.ReturnToPreview') -and (Find 'Editor.Undo').Current.IsEnabled} 'inline view shares standalone dirty history'
    Act 'invoke' 'Editor.Undo' $editorHandle;Wait {-not (InWindow $editorHandle 'Editor.Undo').Current.IsEnabled -and (InWindow $editorHandle 'Editor.Redo').Current.IsEnabled} 'standalone undo returned to clean state'
    Wait {-not (Find 'Editor.Undo').Current.IsEnabled -and (Find 'Editor.Redo').Current.IsEnabled} 'shared undo propagated to inline view'
    Act 'close' '' $editorHandle;Wait {$null -eq (Dialog 'Editor.Window')} 'standalone clean window actually closed'
    Wait {(Find 'Editor.RotateRight').Current.IsEnabled} 'remaining inline view still usable after sibling closes'
    Act 'invoke' 'Editor.ReturnToPreview';Wait {$null -eq (Find 'Editor.ReturnToPreview')} 'last shared editor view leaves cleanly'
    $checks.Add('simultaneous-inline-standalone-shared-history-and-lifetime')
    $checks.Add('standalone-undo-and-clean-actual-close')
    Act 'focus' '' $documentHandle
    Wait {(InWindow $documentHandle 'Preview.Edit').Current.IsEnabled} 'independent preview ready after shared-owner teardown'
    Step 'invoke scoped independent editor entry after shared teardown'
    (InWindow $documentHandle 'Preview.Edit').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {$null -ne (Dialog 'Editor.Window')} 'standalone reopened after owned teardown'
    $editorHandle=[long](Dialog 'Editor.Window').Current.NativeWindowHandle
    EditorLayout $editorHandle 'standalone-editor-clean'
    Wait {(InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'standalone import ready'
    MenuAction 'Editor.Menu.Import' 'Thumbnail' $editorHandle
    function Picker{
        # Enumerate only live owned HWNDs; querying desktop descendants after native dismissal
        # can wait on a stale common-dialog provider despite the picker being already gone.
        $native=[DocViewEditorPopupProbe]::Picker($process.Id)
        if($native){return [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$native)}
        return $null
    }
    Wait {$null -ne (Picker)} 'owned native file picker opened'
    $pickerHandle=[long](Picker).Current.NativeWindowHandle;Step 'cancel native file picker with Escape'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $pickerHandle -Key 'ESC' -TimeoutSeconds 8
    Wait {-not [DocViewEditorPopupProbe]::IsVisibleOwned($pickerHandle,$process.Id) -and (InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'native picker actually closed and editor enabled'
    if((InWindow $editorHandle 'Editor.Undo').Current.IsEnabled){throw 'Cancelled picker changed the draft'}
    # Reuse the scoped popup probe, including actual HWND closure. A desktop-wide
    # descendant query can miss/delay an owned popup after the native file picker closes.
    OpenEditorMenu 'Thumbnail' $editorHandle
    DismissEditorMenu $editorHandle
    $checks.Add('native-picker-and-context-menu-cancel-complete')
    MenuAction 'Editor.Menu.Import' 'Thumbnail' $editorHandle;Wait {$null -ne (Picker)} 'native picker reopened for actual TIFF import'
    $pickerHandle=[long](Picker).Current.NativeWindowHandle
    Step 'choose guarded synthetic TIFF through native filename control'
    $pickerTree=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $pickerHandle -TimeoutSeconds 8
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'import-picker-ui.json') $pickerTree
    # The common dialog gives its ComboBox and inner Edit the same ID; require the exact Edit under our owned picker.
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $pickerHandle -AutomationId '1148' -ControlType 'Edit' -Text $fixtures['DV-TEST-124'].Path -TimeoutSeconds 8
    Step 'confirm owned native file choice'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action invoke -ProcessId $process.Id -WindowHandle $pickerHandle -AutomationId '1' -ControlType 'Button' -TimeoutSeconds 8
    Wait {$null -eq (Picker) -and (InWindow $editorHandle 'Editor.Undo').Current.IsEnabled -and (InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'three TIFF pages imported into PDF draft' 40
    Step 'navigate to sixth page of mixed-format draft'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $editorHandle -AutomationId 'Editor.PageNumber' -Text '6' -TimeoutSeconds 8
    GoEditorPage $editorHandle
    Wait {(InWindow $editorHandle 'Editor.Previous').Current.IsEnabled -and -not (InWindow $editorHandle 'Editor.Next').Current.IsEnabled -and (InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'sixth mixed page reached and navigation completed'
    MenuAction 'Editor.Prepare' 'Page' $editorHandle
    Wait {(InWindow $editorHandle 'Editor.Status').Current.Name -match 'Файл подготовлен' -and (InWindow $editorHandle 'Editor.Undo').Current.IsEnabled} 'native mixed PDF prepared while draft stays dirty' 50
    Act 'invoke' 'Editor.Undo' $editorHandle
    Wait {-not (InWindow $editorHandle 'Editor.Undo').Current.IsEnabled -and (InWindow $editorHandle 'Editor.Redo').Current.IsEnabled} 'one undo removes entire import and invalidates prepared output'
    if((InWindow $editorHandle 'Editor.Status').Current.Name -match 'Файл подготовлен'){throw 'Obsolete prepared-output status survived graph change'}
    $checks.Add('actual-tiff-import-mixed-pdf-preparation-and-one-undo')
    Act 'invoke' 'Editor.RotateRight' $editorHandle;Wait {(InWindow $editorHandle 'Editor.Undo').Current.IsEnabled} 'standalone dirty action before close'
    Act 'close' '' $editorHandle;DialogAction 'Editor.Draft.Window' 'Editor.Draft.Cancel'
    Wait {$null -ne (Dialog 'Editor.Window') -and (InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'standalone close Cancel retains usable editor'
    Act 'close' '' $editorHandle;DialogAction 'Editor.Draft.Window' 'Editor.Draft.Discard'
    Wait {$null -eq (Dialog 'Editor.Window')} 'standalone Discard actually closes editor'
    Act 'close' '' $documentHandle;Wait {$null -eq (Dialog 'Document.Window')} 'owned document preview actually closed'
    $checks.Add('standalone-dirty-cancel-discard-and-owner-close')
    Wait {(Find 'Preview.Stamp').Current.IsEnabled} 'stamp chooser entry ready'
    Act 'invoke' 'Preview.Stamp';Wait {$null -ne (Dialog 'Stamp.Choice.Window')} 'stamp chooser actually opened'
    Wait {(InWindow ([long](Dialog 'Stamp.Choice.Window').Current.NativeWindowHandle) 'Stamp.Choice.Reload').Current.IsEnabled} 'stamp metadata load completed'
    DialogAction 'Stamp.Choice.Window' 'Stamp.Choice.Cancel'
    Wait {(Find 'Preview.Stamp').Current.IsEnabled} 'stamp command usable after chooser cancellation'
    $checks.Add('stamp-chooser-load-cancel-and-actual-close')
    Act 'select' 'Document.119'
    Wait {(Find 'Preview.Status').Current.Name -match 'Страница \d+ из 200' -and (Find 'Preview.Edit').Current.IsEnabled} 'large source ready for busy close'
    Text '1';Wait {(Find 'Preview.Status').Current.Name -match 'Страница 1 из 200'} 'busy-close source first page selected'
    Step 'open large document window for close during native preparation'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $handle -AutomationId 'Archive.Documents' -Key 'CTRL+W' -TimeoutSeconds 8
    Wait {$null -ne (Dialog 'Document.Window')} 'large document window opened'
    $documentHandle=[long](Dialog 'Document.Window').Current.NativeWindowHandle
    Wait {(InWindow $documentHandle 'Preview.Edit').Current.IsEnabled} 'large standalone entry ready'
    Act 'invoke' 'Preview.Edit' $documentHandle;Wait {$null -ne (Dialog 'Editor.Window')} 'large standalone editor opened'
    $editorHandle=[long](Dialog 'Editor.Window').Current.NativeWindowHandle
    Wait {(InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'large standalone editor ready'
    Step 'select all 200 pages using the legacy range field'
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action set-text -ProcessId $process.Id -WindowHandle $editorHandle -AutomationId 'Editor.PageRanges' -Text '1-200' -TimeoutSeconds 8
    $null=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action key -ProcessId $process.Id -WindowHandle $editorHandle -AutomationId 'Editor.PageRanges' -Key 'ENTER' -TimeoutSeconds 8
    $selected=(InWindow $editorHandle 'Editor.Thumbnails').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if(@($selected).Count -ne 200){throw 'Expected all 200 page metadata selections'}
    Wait {(InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'all-page selection and active-page transition completed'
    Act 'invoke' 'Editor.RotateRight' $editorHandle
    Wait {(InWindow $editorHandle 'Editor.Undo').Current.IsEnabled -and (InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'large page rotation admitted'
    MenuAction 'Editor.Prepare' 'Page' $editorHandle
    Wait {-not (InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled} 'native output action still running before close' 5
    CaptureWorkers
    if((InWindow $editorHandle 'Editor.RotateRight').Current.IsEnabled){throw 'Preparation finished before busy-close request'}
    Step 'measure dispatcher accessibility responsiveness during native preparation'
    $busyUiWatch=[Diagnostics.Stopwatch]::StartNew();$busyCaption=(InWindow $editorHandle 'Editor.PageRanges').Current.Name
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'editor-busy-responsiveness.json') ([pscustomobject]@{UiAQueryMs=$busyUiWatch.Elapsed.TotalMilliseconds;PreparationBusyObserved=$true;PhysicalKeyboardLatencyMeasured=$false})
    $closeRequestedUtc=[DateTime]::UtcNow;$closeWatch=[Diagnostics.Stopwatch]::StartNew()
    Act 'close' '' $editorHandle
    Wait {$null -ne (Dialog 'Editor.Draft.Window')} 'busy close drains accepted native action then reviews draft' 60
    DialogAction 'Editor.Draft.Window' 'Editor.Draft.Discard'
    Wait {$null -eq (Dialog 'Editor.Window')} 'busy standalone editor actually closed'
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'busy-close.json') ([pscustomobject]@{PreparationBusyObserved=$true;CloseRequestedUtc=$closeRequestedUtc.ToString('O');CloseThroughDiscardMs=$closeWatch.ElapsedMilliseconds;SourceBytes=$fixtures['DV-TEST-119'].Bytes;SourcePages=200;RotatedPages=200})
    Act 'close' '' $documentHandle;Wait {$null -eq (Dialog 'Document.Window')} 'busy-case preview owner closed'
    $checks.Add('close-during-large-native-preparation-and-explicit-discard')
    CaptureWorkers
    Act 'close' '';Step 'actual application and decoder exit';if(-not $process.WaitForExit(20000) -or $process.ExitCode -ne 0){throw 'Editor owner did not exit cleanly'}
    foreach($child in $children){if(-not $child.WaitForExit(5000)){throw 'Owned decoder survived editor close'}};$checks.Add('actual-process-and-worker-shutdown')
    foreach($fixtureRow in $fixtures.Values){if((Get-FileHash -LiteralPath $fixtureRow.Path -Algorithm SHA256).Hash -ne $fixtureRow.Hash){throw 'Source document changed'}};$checks.Add('all-fixture-sources-unchanged')
    $records=@(Get-ChildItem -LiteralPath (Join-Path $ArtifactDirectory 'logs') -Filter '*.jsonl' -Recurse|ForEach-Object{Get-Content $_.FullName -Encoding UTF8|ForEach-Object{$_|ConvertFrom-Json}})
    if($records|Where-Object{$_.Level -in @('Error','Critical','Fatal')}){throw 'Unexpected editor error/critical log'}
    $workerPeaks=@($records|Where-Object{$_.Properties.EventId.Id -eq 2203})
    if($workerPeaks.Count -eq 0 -or @($workerPeaks|Where-Object{$_.Properties.MetricsAvailable -eq $true}).Count -eq 0){throw 'No actual exited editing-worker memory evidence'}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'editor-exited-worker-peaks.json') ([pscustomobject]@{Records=@($workerPeaks|ForEach-Object{[pscustomobject]@{Mode=$_.Properties.Mode;Available=$_.Properties.MetricsAvailable;PeakWorkingSetBytes=$_.Properties.PeakWorkingSetBytes;PeakCommittedBytes=$_.Properties.PeakCommittedBytes;CpuMs=$_.Properties.CpuMs}});WholeApplicationPeakMeasured=$false;ManagedOnlyAllocationMeasured=$false})
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Checks=$checks;ViewsOnly=[bool]$ViewsOnly;ProductionParity=$false;HardwareGpuVerified=$false;ArchiveSaveTested=$false})
}catch{
    $failure=$_;$failedState=Get-Content (Join-Path $ArtifactDirectory 'state.json') -Raw|ConvertFrom-Json;if($handle -and $process -and -not $process.HasExited){try{Snapshot 'failure'}catch{}}
    if($handle -and $process -and -not $process.HasExited){try{$inspection=& "$PSScriptRoot\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 5;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'failure-ui.json') $inspection}catch{}}
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Checks=$checks;Failure=[string]$failure;FailedState=$failedState;Location=[string]$failure.ScriptStackTrace});throw $failure
}finally{
    if($process){if(-not $process.HasExited){$process.Kill();$null=$process.WaitForExit(5000)};$process.Dispose()}
    foreach($child in $children){try{if(-not $child.HasExited){$child.Kill();$null=$child.WaitForExit(5000)}}finally{$child.Dispose()}}
}
