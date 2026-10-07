<#
.SYNOPSIS
Finite connected A-DEV-05 workspace/navigation/messages/local-audit scenario under the shared stand lease.
.DESCRIPTION
Demo uses isolated in-memory state; SQL mode uses the unchanged existing synthetic guard and SELECT only.
The parent owns the global lease throughout supervised workers and confirms process absence after every case.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory,[switch]$ScenarioWorker,
    [string]$ExpectedSourceSha=$env:DOCVIEW_CORRECTION_SOURCE_SHA,
    [ValidateSet('Demo','Sql','SqlChild','DemoChildConsistency')][string[]]$Cases=@('Demo','Sql','SqlChild'))
$ErrorActionPreference='Stop'
$tools=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. "$tools\Write-DocViewUiScenarioState.ps1"
. "$PSScriptRoot\StandLeaseGuard.ps1"
. "$PSScriptRoot\PageConsistencyEvidence.ps1"
. "$tools\validation\post-merge\Assert-ValidationSource.ps1"
. "$tools\validation\post-merge\OwnedProcessIdentity.ps1"
$source=Assert-DocViewValidationSource -Repository (Split-Path $tools -Parent) -ExpectedSourceSha $ExpectedSourceSha
if(-not $ScenarioWorker){
    $mutex=[Threading.Mutex]::new($false,'Local\DocView.AgentAB.StandLease')
    $usesSql=@($Cases|Where-Object {$_ -in @('Sql','SqlChild')}).Count -gt 0
    $sharedMutex=if($usesSql){[Threading.Mutex]::new($false,'Global\DocView.AgentAB.StandLease')}else{$null}
    $prior=[Environment]::GetEnvironmentVariable('DOCVIEW_WORKSPACE_COMPOSITION_CASE','Process')
    $priorSource=$env:DOCVIEW_CORRECTION_SOURCE_SHA;$env:DOCVIEW_CORRECTION_SOURCE_SHA=$ExpectedSourceSha
    $workerScriptPath=$PSCommandPath
    $null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
    try{
        $acquire={
            $held=$false;$abandoned=$false
            try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true;$abandoned=$true}
            if($held -and $sharedMutex){
                try{$sharedHeld=$sharedMutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$sharedHeld=$true;$abandoned=$true}
                catch{$mutex.ReleaseMutex();throw}
                if(-not $sharedHeld){$mutex.ReleaseMutex();$held=$false}
            }
            [pscustomobject]@{Held=$held;Abandoned=$abandoned}
        }
        $release={try{if($sharedMutex){$sharedMutex.ReleaseMutex()}}finally{$mutex.ReleaseMutex()}}
        $live={Get-DocViewStandProcessFacts -GuiSessionOnly:(-not $usesSql)}
        $run={param($case)
            $env:DOCVIEW_WORKSPACE_COMPOSITION_CASE=$case
            Invoke-DocViewOwnedUiScenario -ScriptPath $workerScriptPath -ArtifactDirectory (Join-Path $ArtifactDirectory $case) -TimeoutSeconds 600 -StepTimeoutSeconds 65
        }
        $prove={param($case) Test-DocViewOwnedCaseExit -CaseDirectory (Join-Path $ArtifactDirectory ($case+'-supervisor'))}
        $record={param($receipt) Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'lease-batch-receipt.json') $receipt}
        $null=Invoke-DocViewStandLeaseBatch -Cases $Cases -Acquire $acquire -Release $release -GetLiveProcesses $live -RunCase $run -ProveOwnExit $prove -WriteReceipt $record
    }finally{
        [Environment]::SetEnvironmentVariable('DOCVIEW_WORKSPACE_COMPOSITION_CASE',$prior,'Process')
        $env:DOCVIEW_CORRECTION_SOURCE_SHA=$priorSource
        $mutex.Dispose()
        if($sharedMutex){$sharedMutex.Dispose()}
    }
    return
}
Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'source.json') $source
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
. "$tools\Write-DocViewUiScenarioState.ps1"
$case=$env:DOCVIEW_WORKSPACE_COMPOSITION_CASE
if($case -notin @('Demo','Sql','SqlChild','DemoChildConsistency')){throw 'Explicit supervised case is required.'}
$script:process=$null;$script:handle=0;$script:root=$null;$script:version=0;$connection=$null
$checks=[Collections.Generic.List[string]]::new();$geometry=[Collections.Generic.List[object]]::new();$children=[Collections.Generic.List[Diagnostics.Process]]::new()
$identities=[Collections.Generic.List[object]]::new();$exitObservations=[Collections.Generic.List[object]]::new();$lastChildScan=[Diagnostics.Stopwatch]::StartNew();$scenarioFailure=$null
function RegisterOwned([Diagnostics.Process]$owned,[string]$kind){
    $identities.Add([pscustomobject]@{Id=$owned.Id;StartTimeUtcTicks=$owned.StartTime.ToUniversalTime().Ticks;Executable=$owned.Path;Kind=$kind})
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-runtime-identities.json') @($identities.ToArray())
}
function Step([string]$name){$script:version++;Write-Host $name;Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'state.json') ([pscustomobject]@{Version=$version;LastAction=$name;ExpectedState=$name;WindowHandle=$handle})}
function Find([string]$id,$scope=$script:root){
    if($null -eq $scope){return $null}
    $items=$scope.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
    foreach($item in $items){
        $parent=$item
        while($parent -and ($parent.Current.ControlType -ne [Windows.Automation.ControlType]::Window -or [string]::IsNullOrEmpty($parent.Current.AutomationId))){$parent=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($parent)}
        # Owned named windows are UIA descendants of the main window. Anonymous menu/combo popup HWNDs keep their named host boundary.
        if($parent -and [long]$parent.Current.NativeWindowHandle -eq $handle){return $item}
    }
    return $null
}
function Wait([scriptblock]$condition,[string]$expected,[int]$DeadlineSeconds=25){Step $expected;$watch=[Diagnostics.Stopwatch]::StartNew();do{if($process -and -not $process.HasExited -and $lastChildScan.ElapsedMilliseconds -ge 1000){TrackDecoders;$lastChildScan.Restart()};if(& $condition){return};if($process -and $process.HasExited){throw 'Owned application exited unexpectedly'};Start-Sleep -Milliseconds 80}while($watch.Elapsed.TotalSeconds -lt $DeadlineSeconds);throw $expected}
function Act([string]$action,[string]$id,[string]$value=''){
    Step "$action $id";$parameters=@{Action=$action;ProcessId=$process.Id;WindowHandle=$handle;AutomationId=$id;TimeoutSeconds=8}
    if($action -eq 'set-text'){$parameters.Text=$value};if($action -eq 'key'){$parameters.Key=$value}
    $null=& "$tools\Invoke-DocViewUi.ps1" @parameters
}
function Capture([string]$name){Step "checkpoint $name";$null=& "$tools\Invoke-DocViewUi.ps1" -Action screenshot -ProcessId $process.Id -WindowHandle $handle -OutputPath (Join-Path $ArtifactDirectory ($name+'-'+$version+'.png')) -TimeoutSeconds 8}
function Bounds([string]$id){$item=Find $id;if(-not $item){throw "Missing $id"};$item.Current.BoundingRectangle}
function Window([string]$id){
    $condition=[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id))
    $desktop=[Windows.Automation.AutomationElement]::RootElement
    $item=$desktop.FindFirst([Windows.Automation.TreeScope]::Children,$condition);if($item){return $item}
    $parents=$desktop.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
    foreach($parent in $parents){$item=$parent.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition);if($item){return $item}}
    return $null
}
function Host([long]$hwnd){$script:handle=$hwnd;$script:root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hwnd)}
function Page([int]$page){
    # Existing worker permits two finite 20-second read-only attempts including its CPU fallback; observe the whole contract.
    Wait {(Find 'Preview.Status').Current.Name -match ('^Страница '+$page+' из 3') -and (Find 'Preview.Go').Current.IsEnabled} "current page $page" 50
}
function PageFacts {
    $combo=Find 'Preview.PageNumber'
    $value=$combo.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
    $selected=(Find 'Preview.Thumbnails').GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).GetCurrentSelection()
    if($selected.Count -ne 1){throw 'Expected one selected thumbnail'}
    [pscustomobject]@{WindowHandle=$handle;Combo=$value;SelectedThumbnail=$selected[0].Current.AutomationId;
        Footer=(Find 'Preview.Status').Current.Name;NavigationReady=(Find 'Preview.Go').Current.IsEnabled}
}
function Menu([string]$group,[string]$id){
    Act 'focus' $group;(Find $group).GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$item=Find $id;$item -and -not $item.Current.IsOffscreen} "visible menu $id"
    if(-not (Find $id).Current.IsEnabled){throw "Disabled $id"};(Find $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Placement([int]$value){
    Act 'focus' 'Menu.Settings';(Find 'Menu.Settings').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    (Find 'Messages.Placement').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait {$item=Find ('Messages.Placement.'+$value);$item -and -not $item.Current.IsOffscreen} 'placement menu ready'
    (Find ('Messages.Placement.'+$value)).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait {(Bounds 'Messages.List').Height -ge 40} 'visible bounded message viewport'
}
function Ready{Wait {$item=Find 'Archive.Refresh';$item -and $item.Current.IsEnabled} 'workspace idle'}
function Query([string]$sql,$parameters=@{}){
    $command=$connection.CreateCommand();$command.CommandTimeout=10;$command.CommandText=$sql
    try{foreach($key in $parameters.Keys){$null=$command.Parameters.AddWithValue($key,$parameters[$key])};$table=[Data.DataTable]::new();$reader=$command.ExecuteReader();try{$table.Load($reader)}finally{$reader.Dispose()};return ,$table}finally{$command.Dispose()}
}
function TrackDecoders{
    foreach($entry in @(Get-CimInstance Win32_Process -Filter ('ParentProcessId='+$process.Id))){
        if($entry.Name -ne 'DocView.Imaging.Worker.exe' -or $children.Id -contains [int]$entry.ProcessId){continue}
        try{$child=[Diagnostics.Process]::GetProcessById([int]$entry.ProcessId);$null=$child.Handle;$children.Add($child);RegisterOwned $child 'Decoder'}catch{if(Get-Process -Id ([int]$entry.ProcessId) -ErrorAction SilentlyContinue){throw}}
    }
}
function CloseRoot{
    Act 'close' '';Step 'actual normal application and decoder exits'
    if(-not $process.WaitForExit(15000) -or $process.ExitCode -ne 0){throw 'Root did not exit normally'}
    $exitObservations.Add([pscustomobject]@{Kind='Application';Id=$process.Id;Exited=$true;ExitCode=$process.ExitCode})
    foreach($child in $children){if(-not $child.WaitForExit(5000) -or $child.ExitCode -ne 0){throw 'Owned decoder did not exit normally'}}
}
try{
    $exe=[IO.Path]::GetFullPath((Join-Path $tools '..\src\DocView.Presentation.Wpf\bin\Release\net10.0-windows\DocView.Presentation.Wpf.exe'))
    $profile=Join-Path $ArtifactDirectory 'display-profile.json'
    $start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false
    $start.EnvironmentVariables['DOCVIEW_ENVIRONMENT']='Development';$start.EnvironmentVariables['DOCVIEW_LOG_DIRECTORY']=Join-Path $ArtifactDirectory 'logs'
    $start.EnvironmentVariables.Remove('DOCVIEW_WEB_FORM_FALLBACK');$start.EnvironmentVariables.Remove('DOCVIEW_WEB_ALLOWED_ORIGINS')
    if($case -in @('Demo','DemoChildConsistency')){$start.Arguments='--demo --demo-substitution --demo-display-profile "'+$profile+'"';$row='Document.1'}
    else{
        Step 'unchanged existing synthetic SQL guard; SELECT only'
        $connection=[Data.SqlClient.SqlConnection]::new('Server=localhost;Database=Документы;Integrated Security=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.WorkspaceCompositionReadOnlyGui');$connection.Open()
        $guard=Query @'
SELECT CASE WHEN CONVERT(nvarchar(128),SERVERPROPERTY('MachineName'))=@Machine
AND CONVERT(nvarchar(128),SERVERPROPERTY('Edition')) LIKE '%Developer%'
AND (SELECT COUNT(*) FROM dbo.Документы)=140
AND NOT EXISTS(SELECT 1 FROM dbo.Документы WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%')
AND EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE КодСотрудника=1 AND SID=SUSER_SID() AND Login='docview.test.operator' AND Примечания='DOCVIEW-TEST-v1')
THEN 1 ELSE 0 END AS Allowed
'@ @{Machine=$env:COMPUTERNAME}
        if([int]$guard.Rows[0].Allowed -ne 1){throw 'Existing SQL guard refused; no reseeding/rights override.'}
        $fixture=Query "SELECT w.КодДокументаВРаботе AS WorkId FROM dbo.Документы d JOIN dbo.ДокументыВРаботе w ON w.КодДокумента=d.КодДокумента AND w.КодСотрудника=1 AND w.КодПапкиДокументов IS NULL WHERE d.КодДокумента=125 AND d.НомерДокумента='DV-TEST-125'"
        if($fixture.Rows.Count -ne 1){throw 'Exact existing fixture missing'};$row='Document.'+[int]$fixture.Rows[0].WorkId
        $before=Query 'SELECT * FROM dbo.Документы WHERE КодДокумента=125'
        $start.EnvironmentVariables['DOCVIEW_SQL_AUTH']='Windows';$start.EnvironmentVariables['DOCVIEW_SQL_SERVER']='localhost'
    }
    Step 'launch owned workspace';$script:process=[Diagnostics.Process]::Start($start);$null=$process.Handle
    RegisterOwned $process 'Application'
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
    Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'owned main HWND';$main=[long]$process.MainWindowHandle;Host $main
    Ready;Wait {$null -ne (Find $row)} 'bounded initial document page'
    $visual=$root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
    if($visual.Current.WindowVisualState -ne [Windows.Automation.WindowVisualState]::Maximized){throw 'Default main not maximized'}
    $tree=Bounds 'Archive.Folders';$viewport=Bounds 'Preview.ImageViewport';$fraction=$tree.Width/($tree.Width+$viewport.Width)
    if($fraction -lt .18 -or $fraction -gt .32){throw 'Default navigation width not approximately one quarter'}
    Act 'select' $row;Page 1;TrackDecoders
    $variant=Bounds 'Preview.Variants';$first=Bounds 'Preview.First'
    if($first.Bottom -gt $variant.Top+1){throw 'Viewer command band is not in the global upper tools region'}
    if($case -notin @('SqlChild','DemoChildConsistency')){
    Act 'invoke' 'Preview.Last';Page 3;Act 'invoke' 'Preview.First';Page 1
    Act 'set-text' 'Preview.PageNumber' '2';Act 'key' 'Preview.PageNumber' 'ENTER';Page 2
    Act 'set-text' 'Preview.PageNumber' 'abc';Act 'key' 'Preview.PageNumber' 'ENTER'
    Wait {(Find 'Preview.Status').Current.Name -match 'номер страницы'} 'invalid page remains explicit without navigation'
    Act 'set-text' 'Preview.PageNumber' '2';Act 'key' 'Preview.PageNumber' 'ENTER';Page 2
    Act 'key' 'Preview.Next' 'CTRL+N';Page 3;Act 'key' 'Preview.Previous' 'CTRL+B';Page 2
    Act 'focus' 'Preview.PageNumber';Act 'key' 'Preview.PageNumber' 'ALT+DOWN';Act 'key' 'Preview.PageNumber' 'DOWN';Act 'key' 'Preview.PageNumber' 'ENTER';Page 3
    Capture 'host-tools-page-combo';$checks.Add('global-band-editable-page-combo-boundaries-invalid-text-enter-source-hotkeys')
    }
    if($case -eq 'DemoChildConsistency'){
        # Reproduce the historical main3/child1->2 sequence, without the old GUI matrices or SQL access.
        Act 'invoke' 'Preview.Last';Page 3
        Act 'select' 'Preview.Variant.Image.10011';Page 1;Act 'select' 'Preview.Variant.Image.10010';Page 3
        Act 'invoke' 'Toolbar.NewWindow';Wait {$null -ne (Window 'Document.Window')} 'independent three-page child'
        $child=[long](Window 'Document.Window').Current.NativeWindowHandle;Host $child;Page 1
        Act 'invoke' 'Preview.Next';Page 2
        Wait {$facts=PageFacts;$facts.Combo -eq '2' -and $facts.SelectedThumbnail -eq 'Preview.Thumbnail.2' -and $facts.NavigationReady} 'committed child combo and thumbnail page2'
        $beforeCapture=PageFacts;$image=Bounds 'Preview.Page';$viewport=Bounds 'Preview.ImageViewport';$windowBounds=$root.Current.BoundingRectangle
        Capture 'child-page2-consistent'
        $png=Join-Path $ArtifactDirectory ('child-page2-consistent-'+$version+'.png');$afterCapture=PageFacts
        # Preserve both samples even when the later consistency/pixel check fails; failure cannot erase its causal inputs.
        Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'capture-observation.json') ([pscustomobject]@{
            RequestedPage=2;InitialChildPage=1;BeforeCapture=$beforeCapture;AfterCapture=$afterCapture;
            Screenshot=[IO.Path]::GetFileName($png);CapturedUtc=[DateTime]::UtcNow.ToString('o')})
        if(($beforeCapture|ConvertTo-Json -Compress) -ne ($afterCapture|ConvertTo-Json -Compress)){throw 'Page observation changed across capture'}
        $paint=Get-DocViewSyntheticPaintEvidence -Path $png -Left ([int][math]::Ceiling([math]::Max($image.Left,$viewport.Left)-$windowBounds.Left+4)) -Top ([int][math]::Ceiling([math]::Max($image.Top,$viewport.Top)-$windowBounds.Top+4)) -Right ([int][math]::Floor([math]::Min($image.Right,$viewport.Right)-$windowBounds.Left-4)) -Bottom ([int][math]::Floor([math]::Min($image.Bottom,$viewport.Bottom)-$windowBounds.Top-4))
        if($paint.Page -ne 2 -or $afterCapture.Footer -notmatch '^Страница 2 из 3'){throw 'Painted page and committed navigation disagree'}
        $historical=Join-Path $tools '..\docs\audits\agent-a-desktop-evidence\a05-child-band.png'
        $oldPaint=Get-DocViewSyntheticPaintEvidence -Path $historical -Left 150 -Top 130 -Right 960 -Bottom 660
        # Same native child size/font, exact glyph region: historical footer versus UIA-confirmed current page2.
        $oldFooterHash=Get-DocViewPixelRegionHash -Path $historical -Left 12 -Top 674 -Width 76 -Height 14
        $newFooterHash=Get-DocViewPixelRegionHash -Path $png -Left 12 -Top 674 -Width 76 -Height 14
        Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'page-consistency.json') ([pscustomobject]@{
            ObservationId=[guid]::NewGuid().ToString('N');RequestedPage=2;InitialChildPage=1;BeforeCapture=$beforeCapture;AfterCapture=$afterCapture;
            Painted=$paint;HistoricalPainted=$oldPaint;HistoricalFooterGlyphHash=$oldFooterHash;CurrentFooterGlyphHash=$newFooterHash;
            FooterGlyphsIdentical=($oldFooterHash -eq $newFooterHash);FooterRegion=@(12,674,76,14);
            Scope='Stable externally observed synthetic page publication, not a production decoder revision or new product API'})
        if($oldPaint.Page -ne 2 -or $oldFooterHash -ne $newFooterHash){throw 'Historical footer identity not proven; preserve diagnosis as unresolved'}
        Host $main;Page 3;Host $child;Act 'close' '';Wait {$null -eq (Window 'Document.Window')} 'actual child closure'
        Host $main;Page 3;CloseRoot;$checks.Add('one-stable-child-page2-combo-thumbnail-footer-painted-content-and-historical-footer-pixel-identity')
    }elseif($case -eq 'Demo'){
        Act 'select' 'Preview.Variant.Image.10011';Page 1;Act 'select' 'Preview.Variant.Image.10010';Page 3
        Act 'invoke' 'Toolbar.NewWindow';Wait {$null -ne (Window 'Document.Window')} 'independent document window'
        $child=[long](Window 'Document.Window').Current.NativeWindowHandle;Host $child;Page 1
        if((Bounds 'Preview.First').Bottom -gt (Bounds 'Preview.Variants').Top+1){throw 'Child commands are not in its own upper toolbar'}
        Act 'invoke' 'Preview.Next';Page 2;Capture 'independent-child-page'
        Host $main;Page 3;Host $child;Act 'close' '';Wait {$null -eq (Window 'Document.Window')} 'actual child closure'
        Host $main;Page 3;Act 'invoke' 'Preview.Previous';Page 2;$checks.Add('main-child-independent-command-bands-pages-and-child-close')
        # Create long synthetic message through the existing UI; no simulator back door or shared SQL mutation.
        Act 'invoke' 'Archive.SendMessage';Wait {$null -ne (Window 'Send.Window')} 'owned demo composer'
        $composer=[long](Window 'Send.Window').Current.NativeWindowHandle;Host $composer
        Wait {(Find 'Send.Send').Current.IsEnabled} 'composer ready';Act 'invoke' 'Send.Find'
        Wait {$null -ne (Find 'Send.Employee.2')} 'bounded synthetic recipient';Act 'select' 'Send.Employee.2';Act 'invoke' 'Send.AddEmployee'
        $long=('Синтетическое длинное сообщение: '+(('проверка читаемости текста и прокрутки ')*20)).Trim()
        Act 'set-text' 'Send.Common' $long;Act 'invoke' 'Send.Send';Wait {(Find 'Send.Status').Current.Name -like 'Отправка подтверждена: 1*'} 'demo send confirmed once'
        Act 'invoke' 'Send.Close';Wait {$null -eq (Window 'Send.Window')} 'composer actually drained';Host $main;Ready
        Act 'select' $row;Page 2
        foreach($placement in @(0,1,2)){
            Placement $placement
            $scroll=(Find 'Messages.List').GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern)
            if($scroll.Current.VerticallyScrollable){$scroll.SetScrollPercent(-1,0)}
            Wait {$edits=(Find 'Messages.List').FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Edit));@($edits|Where-Object {$_.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -eq $long}).Count -eq 1} 'entire long message body accessible'
            Capture ('long-message-placement-'+$placement)
            if($scroll.Current.VerticallyScrollable){$beforePercent=$scroll.Current.VerticalScrollPercent;$scroll.Scroll([Windows.Automation.ScrollAmount]::NoAmount,[Windows.Automation.ScrollAmount]::LargeIncrement)
                Wait {$scroll.Current.VerticalScrollPercent -gt $beforePercent} 'actual pixel scroll reaches remaining message text';Capture ('message-scrolled-'+$placement);$scroll.SetScrollPercent(-1,0)}
        }
        $checks.Add('full-long-body-selectable-in-three-message-placements')
        # Finite minimum/normal/max fitting and persisted manual splitter intent.
        Placement 2;$split=Bounds 'Layout.DocumentSplitter';$windowBounds=$root.Current.BoundingRectangle
        Step 'native owned navigation splitter drag';$x=[int]($split.Left+$split.Width/2-$windowBounds.Left);$y=[int]($split.Top+$split.Height/2-$windowBounds.Top)
        $priorWidth=(Bounds 'Archive.Folders').Width
        $null=& "$tools\Invoke-DocViewUi.ps1" -Action drag -ProcessId $process.Id -WindowHandle $handle -X $x -Y $y -EndX ($x+100) -EndY $y -TimeoutSeconds 8
        Wait {[math]::Abs((Bounds 'Archive.Folders').Width-$priorWidth) -gt 20} 'actual splitter changed';Capture 'manual-navigation-width'
        $visual.SetWindowVisualState([Windows.Automation.WindowVisualState]::Normal)
        Wait {$visual.Current.WindowVisualState -eq [Windows.Automation.WindowVisualState]::Normal} 'normal main state'
        $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(1032,530);Wait {[math]::Abs($root.Current.BoundingRectangle.Width-1032) -lt 3} 'normal geometry';Capture 'normal'
        $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(720,430);Wait {[math]::Abs($root.Current.BoundingRectangle.Width-720) -lt 3} 'minimum geometry'
        foreach($placement in @(0,1,2)){
            Placement $placement;$image=Bounds 'Preview.ImageViewport';$grid=Bounds 'Archive.Documents';$messages=Bounds 'Messages.List'
            if($image.Height -lt 80 -or $image.Width -le 0 -or $grid.Height -lt 45 -or $messages.Height -lt 40){throw 'Minimum clipped an essential surface'}
            $geometry.Add([pscustomobject]@{Placement=$placement;Image=$image;Grid=$grid;Messages=$messages});Capture ('minimum-'+$placement)
        }
        $visual.SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized);Wait {$visual.Current.WindowVisualState -eq [Windows.Automation.WindowVisualState]::Maximized} 'maximized again';Page 2
        Act 'select' 'Document.2';Page 1;Act 'select' $row;Page 2
        Act 'invoke' 'Archive.Refresh';Ready;Page 2
        CloseRoot
        $savedProfile=Get-Content -Encoding UTF8 -Raw $profile|ConvertFrom-Json
        $checks.Add('minimum-normal-maximized-switch-refresh-and-finite-close')
        # One reopen checks the same manual profile, not another legacy matrix.
        $process.Dispose();$script:process=[Diagnostics.Process]::Start($start);$null=$process.Handle
        RegisterOwned $process 'Application'
        Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-process.json') ([pscustomobject]@{Id=$process.Id;StartTimeUtcTicks=$process.StartTime.ToUniversalTime().Ticks})
        Wait {$process.Refresh();$process.MainWindowHandle -ne [IntPtr]::Zero} 'profile reopen HWND';Host ([long]$process.MainWindowHandle);Ready
        $restored=Get-Content -Encoding UTF8 -Raw $profile|ConvertFrom-Json
        if($null -eq $savedProfile.Layout.PSObject.Properties['LeftFraction'] -or $null -eq $restored.Layout.PSObject.Properties['LeftFraction'] -or
            $savedProfile.Layout.LeftFraction -le .26 -or [math]::Abs($savedProfile.Layout.LeftFraction-$restored.Layout.LeftFraction) -gt .001){throw 'Manual navigation preference missing or changed on reopen'}
        Capture 'manual-profile-restored';CloseRoot;$checks.Add('manual-profile-reopen')
    }elseif($case -eq 'SqlChild'){
        Act 'invoke' 'Toolbar.NewWindow';Wait {$null -ne (Window 'Document.Window')} 'real SQL child viewer'
        $child=[long](Window 'Document.Window').Current.NativeWindowHandle;Host $child;Page 1;TrackDecoders
        $signature=Find 'Signatures.Panel';if(-not $signature){throw 'Child signature pane missing'}
        $sign=Bounds 'Signatures.Panel';$variant=Bounds 'Preview.Variants'
        if($sign.Left -lt $variant.Right-2 -or [math]::Abs($sign.Top-$variant.Top) -gt 8){throw 'Child signatures are not beside upper variants'}
        $signature.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Wait {$null -ne (Find 'Signatures.Rows') -and (Find 'Signatures.Reload').Current.IsEnabled} 'child lazy signatures ready';Capture 'child-upper-signatures'
        $root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(600,400)
        Wait {[math]::Abs($root.Current.BoundingRectangle.Width-600) -lt 3} 'child minimum size'
        if((Bounds 'Preview.ImageViewport').Height -lt 80){throw 'Expanded child header consumed the minimum image viewport'}
        Capture 'child-minimum-signatures'
        $scrolls=$signature.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsScrollPatternAvailableProperty,$true))
        foreach($candidate in $scrolls){$pattern=$candidate.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern);if($pattern.Current.VerticallyScrollable){$pattern.SetScrollPercent(-1,100);break}}
        Wait {$reload=Find 'Signatures.Reload';$reload -and -not $reload.Current.IsOffscreen -and $reload.Current.IsEnabled} 'minimum signature actions reachable by bounded scroll'
        Act 'invoke' 'Signatures.Reload';Wait {(Find 'Signatures.Reload').Current.IsEnabled} 'minimum explicit readonly signature reload complete';Capture 'child-minimum-signature-actions'
        $signature.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        Act 'invoke' 'Preview.Next';Page 2;Host $main;Page 1;Host $child;Act 'close' '';Wait {$null -eq (Window 'Document.Window')} 'SQL child actual closure'
        Host $main;Page 1;Act 'invoke' 'Preview.Next';Page 2;TrackDecoders;CloseRoot
        $after=Query 'SELECT * FROM dbo.Документы WHERE КодДокумента=125'
        foreach($column in $before.Columns){if(-not [Collections.StructuralComparisons]::StructuralEqualityComparer.Equals($before.Rows[0][$column.ColumnName],$after.Rows[0][$column.ColumnName])){throw 'Child signature display changed metadata'}}
        $checks.Add('independent-SQL-child-upper-lazy-signatures-minimum-image-budget-and-normal-close-no-metadata-write')
    }else{
        $signature=Find 'Signatures.Panel';if(-not $signature){throw 'Existing signature pane unavailable'}
        $sign=Bounds 'Signatures.Panel';$variant=Bounds 'Preview.Variants'
        if($sign.Left -lt $variant.Right-2 -or [math]::Abs($sign.Top-$variant.Top) -gt 8){throw 'Signatures are not in the upper section right of variants'}
        $signature.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Wait {$null -ne (Find 'Signatures.Rows') -and (Find 'Signatures.Reload').Current.IsEnabled} 'existing lazy signatures ready'
        Capture 'upper-variants-signatures';$signature.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        Act 'invoke' 'Toolbar.Properties';Wait {$null -ne (Window 'Properties.Window')} 'owned properties'
        $properties=[long](Window 'Properties.Window').Current.NativeWindowHandle;Host $properties
        Wait {(Find 'Properties.Creator.View').Current.IsEnabled -and (Find 'Properties.Editor.View').Current.IsEnabled} 'loaded bounded audit labels'
        foreach($role in @('Creator','Editor')){
            $stamp=(Find ('Properties.'+$role+'.Timestamp')).Current.Name
            if($stamp -notmatch '\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}:\d{2}$'){throw 'Audit seconds/source date format missing'}
            Act 'invoke' ('Properties.'+$role+'.View');Wait {$null -ne (Window 'Properties.Audit.Window')} 'owned local audit card';Host ([long](Window 'Properties.Audit.Window').Current.NativeWindowHandle)
            if((Find 'Properties.Audit.Unavailable').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -notlike 'Профиль и контакты недоступны*'){throw 'Card invented an external profile'}
            Capture ('local-'+$role);Act 'invoke' 'Properties.Audit.Close';Wait {$null -eq (Window 'Properties.Audit.Window')} 'actual audit card closure';Host $properties
        }
        Capture 'properties-source-dates';Act 'invoke' 'Properties.Close';Wait {$null -eq (Window 'Properties.Window')} 'actual properties closure';Host $main;Ready
        Act 'invoke' 'Toolbar.Properties';Wait {$null -ne (Window 'Properties.Window')} 'properties reopened';Host ([long](Window 'Properties.Window').Current.NativeWindowHandle)
        Wait {(Find 'Properties.Creator.View').Current.IsEnabled} 'reopened audit ready';Act 'invoke' 'Properties.Creator.View';Wait {$null -ne (Window 'Properties.Audit.Window')} 'audit reopened before owner close'
        Host $main;CloseRoot
        $after=Query 'SELECT * FROM dbo.Документы WHERE КодДокумента=125'
        foreach($column in $before.Columns){if(-not [Collections.StructuralComparisons]::StructuralEqualityComparer.Equals($before.Rows[0][$column.ColumnName],$after.Rows[0][$column.ColumnName])){throw 'Read-only audit changed metadata'}}
        $checks.Add('exact-existing-SQL-guard-lazy-upper-signatures-source-dates-local-cards-owner-close-no-metadata-write')
    }
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'geometry.json') $geometry
    Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$true;Case=$case;Checks=$checks;NativeExitCode=[int]$process.ExitCode;WorkerExitCodes=@($children|ForEach-Object {$_.ExitCode});ReadOnlySql=($case -notin @('Demo','DemoChildConsistency'))})
}catch{
    $failure=$_;$scenarioFailure=$failure
    try{if($process -and -not $process.HasExited -and $handle){Capture 'first-failure';$null=& "$tools\Invoke-DocViewUi.ps1" -Action inspect -ProcessId $process.Id -WindowHandle $handle -TimeoutSeconds 3|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 (Join-Path $ArtifactDirectory 'failure-tree.json')}}catch{}
    try{Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'result.json') ([pscustomobject]@{Success=$false;Case=$case;Checks=$checks;Failure=[string]$failure})}catch{Write-Warning 'Failure receipt could not be written; original scenario failure retained.'};throw $failure
}finally{
    $exitProven=$true
    if($process){
        try{if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F|Out-Null}}catch{$exitProven=$false}
        $observation=Get-DocViewOwnedExitObservation $process 'Application'
        if(-not $observation.Exited){$exitProven=$false};$exitObservations.Add($observation)
    }
    foreach($child in $children){
        $observation=Get-DocViewOwnedExitObservation $child 'Decoder'
        if(-not $observation.Exited){$exitProven=$false};$exitObservations.Add($observation)
        try{$child.Dispose()}catch{$exitProven=$false}
    }
    try{Write-DocViewScenarioJson (Join-Path $ArtifactDirectory 'owned-exit-observations.json') ([pscustomobject]@{OwnExitProven=$exitProven;Processes=@($exitObservations.ToArray())})}catch{$exitProven=$false}
    try{if($process){$process.Dispose()};if($connection){$connection.Dispose()}}catch{$exitProven=$false}
    if(-not $exitProven -and -not $scenarioFailure){throw 'OwnedExitUnproven: cleanup did not observe actual exit; next case must not run.'}
}
