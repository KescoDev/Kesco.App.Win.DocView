[CmdletBinding()]
param([string]$EvidenceRoot = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ui = Join-Path $repo 'docs/ui-parity/legacy-polish-09'
$audit = Join-Path $repo 'docs/audits/agent-b-legacy-ui-polish-2026-10-10'
New-Item -ItemType Directory -Force -Path $ui,$audit | Out-Null
$baseline='2da3bcfaf523a4a2d0164d3039e7df5c953b3161'
$product='0dd9fa36b71df3cb628194d97d25322b6ac6f60c'
$ownership=Get-Content (Join-Path $repo 'docs/tasks/non-fax-logic-ui-ownership-2026-10-10.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$legacy=Import-Csv (Join-Path $repo 'docs/ui-parity/unification-2026-10-08/inventory.csv') -Encoding UTF8
$reviews=@(Get-Content (Join-Path $EvidenceRoot 'DocView-Polish09-reviewed-sheets.txt') -Encoding UTF8 | Sort-Object -Unique)
$runs=@()
foreach($name in @('DocView-Polish09-final-runs.jsonl','DocView-Polish09-supplemental-runs.jsonl')) {
    $runs+=@(Get-Content (Join-Path $EvidenceRoot $name) -Encoding UTF8 | ForEach-Object { $_ | ConvertFrom-Json })
}
$captures=@(); $keyboard=@(); $images=@(); $receipts=@(); $dpi=@()
foreach($run in $runs) {
    $dir=Get-Item -LiteralPath $run.Output
    $state=Get-Content (Join-Path $dir.FullName 'source-state.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $dest=Join-Path $audit ('evidence/'+$dir.Name)
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    foreach($name in @('source-state.json','loaded-binaries.json','supervisor-result.json','owned-process.json','invocation-release.json','cases.json','keyboard-evidence.json','keyboard-failures.json','shell-geometry.json','system-button-states.json')) {
        $f=Join-Path $dir.FullName $name
        if(Test-Path -LiteralPath $f) { Copy-Item -LiteralPath $f -Destination $dest }
    }
    $receipt=Get-Content (Join-Path $dir.FullName 'supervisor-result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $release=Get-Content (Join-Path $dir.FullName 'invocation-release.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $receipts+=[pscustomobject]@{Invocation=$dir.Name;Mode=$run.Mode;Language=$run.Language;Head=$state.Head;Success=$receipt.Success;NormalExit=$receipt.NormalExit;ActualExit=$receipt.ActualExit;ForcedCleanup=$receipt.ForcedCleanup;MutexReturned=$release.MutexReturned;SharedAdmission=$release.SharedAdmission}
    $visual=Get-Content (Join-Path $dir.FullName 'visual-captures.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $sorted=@(Get-ChildItem -LiteralPath $dir.FullName -Filter '*native.png' | Sort-Object Name)
    foreach($v in $visual) {
        $index=[array]::IndexOf(@($sorted.Name),$v.NativeImage.File)
        $reviewed=($reviews -contains ($dir.Name+'|'+[Math]::Floor($index/4))) -or ($reviews -contains ($dir.Name+'|'+$v.NativeImage.File))
        $view=$v.View
        if($view -eq 'Window' -and $v.Scenario -like 'messages-*'){$view='MessagePane'}
        if($view -eq 'Window' -and $v.Scenario -like 'signatures-*'){$view='DocumentSignaturesPane'}
        $captures+=[pscustomobject]@{View=$view;Scenario=$v.Scenario;Language=$run.Language;Size=$v.Size;Mode=$run.Mode;Invocation=$dir.Name;File=$v.NativeImage.File;Sha256=$v.NativeImage.Sha256;Reviewed=$reviewed;Head=$state.Head;Dpi=$v.NativeDpi;Awareness=$v.DpiAwareness;WorkArea=($v.WorkArea | ConvertTo-Json -Compress);Font=$v.Font;FontSize=$v.FontSize;LayoutPassed=$v.LayoutPassed}
        $images+=[pscustomobject]@{Invocation=$dir.Name;File=$v.NativeImage.File;Sha256=$v.NativeImage.Sha256;Kind='OWNED_HWND_CLIENT_PRINTWINDOW';PersonallyReviewed=$reviewed;Language=$run.Language;View=$view;Scenario=$v.Scenario;Size=$v.Size}
    }
    $f=Join-Path $dir.FullName 'keyboard-evidence.json'
    if(Test-Path -LiteralPath $f){$entries=Get-Content -LiteralPath $f -Raw -Encoding UTF8 | ConvertFrom-Json; foreach($k in $entries) {
        $keyboard+=[pscustomobject]@{Invocation=$dir.Name;Language=$run.Language;View=$k.View;Scenario=$k.Scenario;Status=$k.NativeStatus;NativeKeys=$k.NativeKeys;TabSteps=@($k.Routes | Where-Object {-not $_.Reverse}).Count;ShiftTabSteps=@($k.Routes | Where-Object Reverse).Count;Interactions=($k.Interactions | ConvertTo-Json -Compress -Depth 8);MissingAccessibleNames=@($k.Peers | Where-Object {$_.IsTabStop -and -not $_.Name}).Count;MissingLabelAssociations=@($k.Peers | Where-Object {$_.IsTabStop -and $_.Type -in @('TextBox','ComboBox','DatePicker') -and -not $_.LabeledBy}).Count;ScreenReader=$k.ScreenReader;Evidence=('evidence/'+$dir.Name+'/keyboard-evidence.json')}
    }}
    $f=Join-Path $dir.FullName 'keyboard-failures.json'
    if(Test-Path -LiteralPath $f){$entries=Get-Content -LiteralPath $f -Raw -Encoding UTF8 | ConvertFrom-Json; foreach($k in $entries) {
        $keyboard+=[pscustomobject]@{Invocation=$dir.Name;Language=$run.Language;View=$k.View;Scenario=$k.Scenario;Status='FAILED_COMBO_ESCAPE';NativeKeys=$true;TabSteps='';ShiftTabSteps='';Interactions=$k.Message;MissingAccessibleNames='';MissingLabelAssociations='';ScreenReader=$false;Evidence=('evidence/'+$dir.Name+'/keyboard-failures.json')}
    }}
}
$inventory=@()
foreach($path in $ownership.B.existing_product_files) {
    $sha=git -C $repo rev-parse ($product+':'+$path)
    $oldsha=git -C $repo rev-parse ($baseline+':'+$path)
    $classes=@()
    if($path.EndsWith('.cs')) {
        $source=Get-Content (Join-Path $repo $path) -Raw -Encoding UTF8
        $classes=@([regex]::Matches($source,'(?m)^\s*(?:(?:public|internal|private|protected|static|sealed|partial|abstract|readonly|file|new)\s+)*(?:class|struct|enum|record(?:\s+struct|\s+class)?)\s+(\w+)') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique)
    }
    if(-not $classes.Count){$classes=@('[asset or data]')}
    foreach($class in $classes) {
        if($class -match '(?i)fax') {$inventory+=[pscustomobject]@{Path=$path;Class=$class;Mode='';SourceBlob=$sha;BaselineBlob=$oldsha;Changed=($sha -ne $oldsha);LegacyReference='';LegacyRuntime='NOT_RUN';CurrentStyle='';RuntimeStatus='FAX_DEFERRED_NO_ACTION';Finding='User-deferred symbol in mixed owned file';Evidence=''};continue}
        $reference=@($legacy | Where-Object {$_.Path -eq $path -or $_.View -eq $class} | ForEach-Object LegacyReference | Sort-Object -Unique) -join '; '
        if(-not $reference){$reference='docs/ui-parity/window-inventory.csv; docs/ui-parity/legacy-reference-map.md (SOURCE_REFERENCE; no claimed exact runtime pair)'}
        $proof=@($captures | Where-Object View -eq $class)
        if($proof.Count){foreach($v in $proof){
            $inventory+=[pscustomobject]@{Path=$path;Class=$class;Mode=($v.Scenario+'/'+$v.Size+'/'+$v.Language);SourceBlob=$sha;BaselineBlob=$oldsha;Changed=($sha -ne $oldsha);LegacyReference=$reference;LegacyRuntime='NOT_RUN';CurrentStyle=($v.Font+'/'+$v.FontSize);RuntimeStatus=$(if($v.Reviewed){'NATIVE96_PERSONAL_VISUAL_REVIEW'}else{'NATIVE96_CAPTURE_ONLY_SOURCE_UNCHANGED_OR_UNREVIEWED'});Finding='Keyboard/locale/environment limitations are separate; see findings.md';Evidence=($v.Invocation+'/'+$v.File)}
        }}else{
            $status=if($class -eq 'DocumentSaveStandWindow'){'BLOCKED_SCOPE_LIFECYCLE_SEAM'}elseif($class -eq 'WebSelectionWindow'){'NATIVE96_VISUAL_CAPTURE_FUNCTIONAL_CLOSE_FAILED_H03'}elseif($sha -eq $oldsha){'UNCHANGED_EXACT_SOURCE_REFERENCE'}else{'SHARED_HELPER_OR_DATA_SOURCE_REVIEW_PARENT_RUNTIME'}
            $inventory+=[pscustomobject]@{Path=$path;Class=$class;Mode='source/helper/asset';SourceBlob=$sha;BaselineBlob=$oldsha;Changed=($sha -ne $oldsha);LegacyReference=$reference;LegacyRuntime='NOT_RUN';CurrentStyle='source review';RuntimeStatus=$status;Finding='No independent runtime acceptance; parent surfaces and precise gaps in findings.md';Evidence='SourceBlob; runtime-scenes.csv; findings.md'}
        }
    }
}
if(@($inventory.Path | Sort-Object -Unique).Count -ne 147){throw 'Incomplete ownership inventory'}
$inventory | Export-Csv (Join-Path $ui 'inventory.csv') -NoTypeInformation -Encoding UTF8
$captures | Export-Csv (Join-Path $ui 'runtime-scenes.csv') -NoTypeInformation -Encoding UTF8
$images | Export-Csv (Join-Path $ui 'image-manifest.csv') -NoTypeInformation -Encoding UTF8
$keyboard | Export-Csv (Join-Path $ui 'keyboard-accessibility.csv') -NoTypeInformation -Encoding UTF8
$receipts | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $audit 'final-invocations.json') -Encoding UTF8
$reviews | Set-Content (Join-Path $ui 'personally-reviewed-images.txt') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $EvidenceRoot 'DocView-Polish09-contracts.json') -Destination (Join-Path $audit 'source-contracts.json')
foreach($row in $captures){$dpi+=[pscustomobject]@{View=$row.View;Scenario=$row.Scenario;Language=$row.Language;Size=$row.Size;ExpectedDpi=96;ActualDpi=$row.Dpi;Awareness=$row.Awareness;WorkArea=$row.WorkArea;Status='ACTUAL_HWND_NATIVE96';Source=$row.Head;Invocation=$row.Invocation;Command='Invoke-PolishProof.ps1 -Mode '+$row.Mode+' -ExpectedDpi 96 -Language '+$row.Language}}
foreach($name in @('DocView-Polish09-after-priority-8149061913d347049b3e131365a165c4','DocView-Polish09-after-priority-b11facd2ef0a4401a711e463bb8e8d1c','DocView-Polish09-after-priority-45d063188658446baa3b8df96854ae8d','DocView-Polish09-after-web-ad34f2fda2744ac284e970c36d17c998')) {
    $dir=Join-Path $EvidenceRoot $name; $dest=Join-Path $audit ('evidence/'+$name); New-Item -ItemType Directory -Force -Path $dest | Out-Null
    foreach($f in @('source-state.json','loaded-binaries.json','supervisor-result.json','owned-process.json','invocation-release.json','dpi-blocked.json','dispatcher-failure.json')){ $file=Join-Path $dir $f; if(Test-Path -LiteralPath $file){Copy-Item -LiteralPath $file -Destination $dest} }
    $file=Join-Path $dir 'dpi-blocked.json'
    if(Test-Path -LiteralPath $file){$b=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json;$dpi+=[pscustomobject]@{View='priority matrix';Scenario='preflight';Language='ru';Size='';ExpectedDpi=$b.expectedDpi;ActualDpi=$b.actualDpi;Awareness='See native96 receipts';WorkArea='1920x1032 (native96 only)';Status='BLOCKED_ENV';Source='3726565f61a1e372ec1de5bedcd458ce96e936cf';Invocation=$name;Command='Invoke-PolishProof.ps1 -Mode priority -ExpectedDpi '+$b.expectedDpi}}
}
$dpi | Export-Csv (Join-Path $ui 'dpi-matrix.csv') -NoTypeInformation -Encoding UTF8
$earlierImages=@(); $earlyReceipts=@()
foreach($dir in @(Get-ChildItem -LiteralPath $EvidenceRoot -Directory -Filter 'DocView-Polish09-before-*') + @(Get-Item -LiteralPath (Join-Path $EvidenceRoot 'DocView-Polish09-after-web-ad34f2fda2744ac284e970c36d17c998'))) {
    $sorted=@(Get-ChildItem -LiteralPath $dir.FullName -Filter '*native.png' | Sort-Object Name)
    foreach($f in $sorted) {
        $index=[array]::IndexOf(@($sorted.Name),$f.Name)
        $reviewed=($reviews -contains ($dir.Name+'|'+[Math]::Floor($index/4))) -or ($reviews -contains ($dir.Name+'|'+$f.Name))
        $earlierImages+=[pscustomobject]@{Invocation=$dir.Name;File=$f.Name;Sha256=(Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash;Kind='OWNED_HWND_CLIENT_PRINTWINDOW';PersonallyReviewed=$reviewed;BaselineQualification='Early staged capture: target view not yet edited; not a claim that every before artifact was built from clean baseline'}
    }
    $dest=Join-Path $audit ('earlier-evidence/'+$dir.Name); New-Item -ItemType Directory -Force -Path $dest | Out-Null
    foreach($f in @('source-state.json','supervisor-result.json','owned-process.json','invocation-release.json','dispatcher-failure.json','cases.json')) {
        $file=Join-Path $dir.FullName $f; if(Test-Path -LiteralPath $file){Copy-Item -LiteralPath $file -Destination $dest}
    }
    $file=Join-Path $dir.FullName 'supervisor-result.json';if(Test-Path -LiteralPath $file){$r=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json;$earlyReceipts+=[pscustomobject]@{Invocation=$dir.Name;Success=$r.Success;NormalExit=$r.NormalExit;ActualExit=$r.ActualExit;ForcedCleanup=$r.ForcedCleanup;ExitCode=$r.ExitCode;FailureType=$r.FailureType}}
}
$earlierImages | Export-Csv (Join-Path $ui 'earlier-image-manifest.csv') -NoTypeInformation -Encoding UTF8
$earlyReceipts | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $audit 'earlier-invocations.json') -Encoding UTF8
[pscustomobject]@{Paths=147;InventoryRows=$inventory.Count;Runs=$runs.Count;NativeCaptures=$captures.Count;PersonallyReviewed=@($images | Where-Object PersonallyReviewed).Count;KeyboardRows=$keyboard.Count;NativeKeyboard=@($keyboard | Where-Object {$_.NativeKeys -and $_.Status -ne 'FAILED_COMBO_ESCAPE'}).Count;FallbackKeyboard=@($keyboard | Where-Object {-not $_.NativeKeys}).Count;KeyboardFailures=@($keyboard | Where-Object Status -eq 'FAILED_COMBO_ESCAPE').Count;MissingNameRows=@($keyboard | Where-Object {$_.MissingAccessibleNames -gt 0}).Count;LabelAssociationGapRows=@($keyboard | Where-Object {$_.MissingLabelAssociations -gt 0}).Count} | ConvertTo-Json | Set-Content (Join-Path $audit 'evidence-counts.json') -Encoding UTF8
Get-Content (Join-Path $audit 'evidence-counts.json') -Raw
