[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$MatrixDirectory,[Parameter(Mandatory=$true)][string]$PriorityDirectory)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$destination=Join-Path $root 'docs/ui-parity/completion-r2-2026-10-10'
[IO.Directory]::CreateDirectory($destination)|Out-Null
$runs=Get-Content -LiteralPath (Join-Path $MatrixDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$priority=Get-Content -LiteralPath (Join-Path $PriorityDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$runs=@($runs)+@($priority)
if($runs.Count -ne 45 -or @($runs|Where-Object {-not $_.Success -or -not $_.ActualExit -or -not $_.MutexReturned}).Count){throw 'Incomplete final matrix'}
$receiptRoot=Join-Path $destination 'receipts'
[IO.Directory]::CreateDirectory($receiptRoot)|Out-Null
$scenes=@();$keyboard=@();$images=@();$peers=@();$failures=@()
foreach($run in $runs){
    $name=$run.Language+'-'+$run.Mode
    $target=Join-Path $receiptRoot $name
    [IO.Directory]::CreateDirectory($target)|Out-Null
    foreach($file in @('source-state.json','loaded-binaries.json','supervisor-result.json','invocation-release.json','owned-process.json','runtime-result.json','cases.json','web-close-matrix.json','form-print-matrix.json','archive-unknown-receipt.json','keyboard-evidence.json','keyboard-failures.json','visual-captures.json','dpi-evidence.json')){
        $source=Join-Path $run.Output $file
        if(Test-Path -LiteralPath $source){Copy-Item -LiteralPath $source -Destination (Join-Path $target $file)}
    }
    $file=Join-Path $run.Output 'keyboard-evidence.json'
    if(Test-Path -LiteralPath $file){
        $views=Get-Content -LiteralPath $file -Raw -Encoding UTF8|ConvertFrom-Json
        foreach($view in $views){
            foreach($interaction in $view.Interactions){$keyboard += [pscustomobject]@{Language=$run.Language;Mode=$run.Mode;View=$view.View;Scenario=$view.Scenario;Native=$view.NativeKeys;Status=$view.NativeStatus;Key=$interaction.Key;Context=$interaction.Context;Passed=$interaction.Passed}}
            foreach($peer in $view.Peers){
                $classification='MEANINGFUL_NAME'
                if(-not $peer.Name){
                    if($peer.PSObject.Properties['HasAutomationPeer'] -and -not $peer.HasAutomationPeer -and $peer.AttachedName){$classification='NAMED_CONTAINER_WITHOUT_AUTOMATION_PEER_NOT_SCREEN_READER_ACCEPTANCE'}
                    elseif($view.View -eq 'DocumentEditorWindow' -or $view.View -eq 'DocumentWindow' -or ($view.View -eq 'Window' -and $view.Scenario -like 'messages-*')){$classification='A_OWNED_COMPOSITION_HANDOFF'}
                    elseif($peer.Type -in @('DataGridCell','DatePickerTextBox','Control')){$classification='GENERATED_PEER_REQUIRES_CONTAINER_CONTEXT_NOT_AUTOMATIC_VIOLATION'}
                    else{$classification='REVIEW_EMPTY_NAME'}
                }
                $peers += [pscustomobject]@{Language=$run.Language;Mode=$run.Mode;View=$view.View;Scenario=$view.Scenario;Type=$peer.Type;Id=$peer.Id;Name=$peer.Name;LabeledBy=$peer.LabeledBy;AttachedName=$peer.AttachedName;HasAutomationPeer=$peer.HasAutomationPeer;Classification=$classification;ScreenReader=$false}
            }
        }
    }
    foreach($failure in $run.KeyboardFailures){
        $items=@($failure)
        if($failure.PSObject.Properties['value']){$items=$failure.value}
        foreach($item in $items){$failures += [pscustomobject]@{Language=$run.Language;Mode=$run.Mode;View=$item.View;Scenario=$item.Scenario;Message=$item.Message;Ownership= $(if($item.View -eq 'DocumentEditorWindow'){'A'}else{'B_REVIEW'})}}
    }
    foreach($file in Get-ChildItem -LiteralPath $run.Output -Filter '*native.png'){
        $images += [pscustomobject]@{Language=$run.Language;Mode=$run.Mode;File=$file.Name;Path=$file.FullName;Sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;Status='CAPTURED; REVIEW FLAGS IN personally-reviewed-images.txt'}
    }
}
$keyboard|Export-Csv -LiteralPath (Join-Path $destination 'keyboard.csv') -NoTypeInformation -Encoding UTF8
$peers|Export-Csv -LiteralPath (Join-Path $destination 'accessibility.csv') -NoTypeInformation -Encoding UTF8
$images|Export-Csv -LiteralPath (Join-Path $destination 'image-manifest.csv') -NoTypeInformation -Encoding UTF8
@($runs)|ConvertTo-Json -Depth 12|Set-Content -LiteralPath (Join-Path $destination 'runs.json') -Encoding UTF8
@($failures)|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $destination 'keyboard-failures.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $env:TEMP 'DocView-r2-contract-final.json') -Destination (Join-Path $destination 'source-contract-audit.json')
Copy-Item -LiteralPath (Join-Path $env:TEMP 'DocView-r2-literals-final.json') -Destination (Join-Path $destination 'literal-inventory.json')
$contract=Get-Content -LiteralPath (Join-Path $destination 'source-contract-audit.json') -Raw -Encoding UTF8|ConvertFrom-Json
$contract.Files|Select-Object Path,Preserved,DeclaredFunctionalDelta,SourceSha256,ContractSha256|Export-Csv -LiteralPath (Join-Path $destination 'inventory.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{Runs=$runs.Count;NativeInteractions=@($keyboard|Where-Object Native).Count;FailedInteractions=@($keyboard|Where-Object {$_.Passed -eq $false}).Count;KeyboardFailures=$failures.Count;Images=$images.Count;Peers=$peers.Count;RemainingEmptyNameReview=@($peers|Where-Object Classification -eq 'REVIEW_EMPTY_NAME').Count}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $destination 'summary.json') -Encoding UTF8
