param(
    [Parameter(Mandatory=$true)][string]$BaselineRoot,
    [Parameter(Mandatory=$true)][string]$ManagedRoot,
    [Parameter(Mandatory=$true)][string]$NativeRoot,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$culture = [Globalization.CultureInfo]::InvariantCulture
$output = [IO.Path]::GetFullPath($OutputRoot)
New-Item -ItemType Directory -Path $output -Force | Out-Null
$inputs = @(
    @{Stage='BeforeManaged';Root=$BaselineRoot},
    @{Stage='AfterManaged';Root=$ManagedRoot},
    @{Stage='AfterNative';Root=$NativeRoot}
)
$summary = @(); $samples = @(); $inventory = @(); $identities = @()
foreach ($inputItem in $inputs) {
    $proof = Get-Content -LiteralPath (Join-Path $inputItem.Root 'proof.json') -Raw | ConvertFrom-Json
    $release = Get-Content -LiteralPath (Join-Path $inputItem.Root 'release.json') -Raw | ConvertFrom-Json
    if (-not $proof.Passed -or -not $release.Released -or @($proof.Samples | Where-Object {-not $_.Ready}).Count -gt 0) {
        throw ('Incomplete or unreleased proof: ' + $inputItem.Stage)
    }
    $identities += [pscustomobject]@{Stage=$inputItem.Stage;SourceVersion=$proof.SourceVersion;Backend=$proof.Backend;Root=$inputItem.Root;Released=$release.Released;Samples=$proof.Samples.Count;Checks=$proof.Checks.Count}
    foreach ($group in ($proof.Samples | Group-Object Route,Format,Phase)) {
        if ($group.Count -ne 5) { throw ('Expected five samples: '+$inputItem.Stage+'/'+$group.Name) }
        $first = $group.Group[0]
        $summary += [pscustomobject]@{
            Stage=$inputItem.Stage;Backend=$proof.Backend;SourceVersion=$proof.SourceVersion
            Route=$first.Route;Format=$first.Format;Phase=$first.Phase;Samples=$group.Count
            MeanMs=(($group.Group|Measure-Object WallMs -Average).Average).ToString('F3',$culture)
            MaxMs=(($group.Group|Measure-Object WallMs -Maximum).Maximum).ToString('F3',$culture)
            DecodesSum=($group.Group|Measure-Object Decodes -Sum).Sum
            PdfOpensSum=($group.Group|Measure-Object PdfOpens -Sum).Sum
            SqlCommandsSum=($group.Group|Measure-Object ActualSqlCommands -Sum).Sum
            BitmapCreationsSum=($group.Group|Measure-Object BitmapCreations -Sum).Sum
            MeanSqlMs=(($group.Group|Measure-Object SqlMs -Average).Average).ToString('F3',$culture)
            MeanPdfDocumentOpenMs=(($group.Group|Measure-Object PdfDocumentOpenMs -Average).Average).ToString('F3',$culture)
            MeanPdfPageOpenMs=(($group.Group|Measure-Object PdfPageOpenMs -Average).Average).ToString('F3',$culture)
            MeanPdfRasterMs=(($group.Group|Measure-Object PdfRasterMs -Average).Average).ToString('F3',$culture)
            MaxCoreCacheBytes=($group.Group|Measure-Object Bytes -Maximum).Maximum
            MeanPresentationWorkingSetMiB=((($group.Group|Measure-Object PresentationWorkingSetBytes -Average).Average)/1MB).ToString('F3',$culture)
            MaxPresentationPeakMiB=((($group.Group|Measure-Object PresentationPeakWorkingSetBytes -Maximum).Maximum)/1MB).ToString('F3',$culture)
            PdfCounterStatus=$(if($proof.PdfCodecCountersAvailable){'Observed'}else{'Unavailable'})
        }
    }
    foreach ($sample in $proof.Samples) {
        $row=[ordered]@{Stage=$inputItem.Stage;Backend=$proof.Backend;SourceVersion=$proof.SourceVersion}
        foreach($property in $sample.PSObject.Properties){$row[$property.Name]=$property.Value}
        $samples += [pscustomobject]$row
    }
    $stageInventory = Import-Csv -LiteralPath (Join-Path $inputItem.Root 'query-inventory.csv')
    if (($stageInventory|Measure-Object Admissions -Sum).Sum -ne ($proof.Samples|Measure-Object ActualSqlCommands -Sum).Sum) {
        throw ('Executor executions differ from provider admissions: '+$inputItem.Stage)
    }
    foreach ($entry in $stageInventory) {
        $inventory += [pscustomobject]@{Stage=$inputItem.Stage;SourceVersion=$proof.SourceVersion;Operation=$entry.Operation;Role=$entry.Role;CommandType=$entry.CommandType;SqlSha256=$entry.SqlSha256;ProviderAdmissions=$entry.Admissions;ActualExecutions=$entry.Admissions;Classification=$entry.Classification;Parameters='Private; exact scope per sample; no cross-request dedup'}
    }
}
$summary | Export-Csv -LiteralPath (Join-Path $output 'timing-summary.csv') -NoTypeInformation -Encoding UTF8
$samples | Export-Csv -LiteralPath (Join-Path $output 'samples.csv') -NoTypeInformation -Encoding UTF8
$inventory | Export-Csv -LiteralPath (Join-Path $output 'query-inventory.csv') -NoTypeInformation -Encoding UTF8
$identities | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'evidence-identities.json') -Encoding UTF8
$identities | Format-Table Stage,Backend,Samples,Checks,Released -AutoSize
