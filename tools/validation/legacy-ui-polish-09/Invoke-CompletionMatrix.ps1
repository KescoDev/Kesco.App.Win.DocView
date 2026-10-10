[CmdletBinding()]
param(
    [string[]]$Modes = @('priority','save','editor','forms','web','extras','features','search','people','catalog','folders','metadata','panes','dialogs','content'),
    [string[]]$Languages = @('ru','en','et')
)
$ErrorActionPreference = 'Stop'
$matrix = Join-Path ([IO.Path]::GetTempPath()) ('DocView-CompletionR2-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($matrix) | Out-Null
[IO.File]::WriteAllText((Join-Path ([IO.Path]::GetTempPath()) 'DocView-completion-r2-matrix-path.txt'), $matrix)
$runs = @()
foreach ($language in $Languages) {
    foreach ($mode in $Modes) {
        try {
            $result = & (Join-Path $PSScriptRoot 'Invoke-PolishProof.ps1') -Mode $mode -Language $language
            $keyboardPath = Join-Path $result.Output 'keyboard-failures.json'
            $failures = @()
            if (Test-Path -LiteralPath $keyboardPath) { $failures = @(Get-Content -LiteralPath $keyboardPath -Raw -Encoding UTF8 | ConvertFrom-Json) }
            $interactionFailures = @()
            $keyboardEvidence = Join-Path $result.Output 'keyboard-evidence.json'
            if (Test-Path -LiteralPath $keyboardEvidence) {
                foreach ($view in @(Get-Content -LiteralPath $keyboardEvidence -Raw -Encoding UTF8 | ConvertFrom-Json)) {
                    foreach ($interaction in @($view.Interactions)) {
                        if ($null -ne $interaction.Passed -and -not $interaction.Passed) {
                            $interactionFailures += [pscustomobject]@{View=$view.View;Scenario=$view.Scenario;Key=$interaction.Key;Context=$interaction.Context}
                        }
                    }
                }
            }
            $entry = [ordered]@{ Mode=$mode; Language=$language; Success=$result.Success; ActualExit=$result.ActualExit; MutexReturned=$result.MutexReturned;
                Output=$result.Output; KeyboardFailures=$failures; InteractionFailures=$interactionFailures }
        }
        catch { $entry = [ordered]@{ Mode=$mode; Language=$language; Success=$false; Failure=$_.Exception.Message } }
        $runs += $entry
        [IO.File]::WriteAllText((Join-Path $matrix 'runs.json'), (ConvertTo-Json -InputObject @($runs) -Depth 8), [Text.UTF8Encoding]::new($false))
        [pscustomobject]$entry | Select-Object Mode,Language,Success,ActualExit,MutexReturned,Output
    }
}
[pscustomobject]@{ Matrix=$matrix; Runs=$runs.Count; SupervisorFailures=@($runs | Where-Object { -not $_.Success }).Count }
