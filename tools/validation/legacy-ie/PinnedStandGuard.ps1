<# Read-only source pin. Git normalization permits LF/CRLF checkouts of the same
accepted guard, while any canonical source change remains a pre-launch denial. #>
function Assert-LegacyIeGuardPin([string]$Repository,[string]$GuardPath){
    $expected='974e976e9e10a3ee3d4c63f3354284cfb416d845'
    $blob=git -C $Repository hash-object --path=tools/validation/ui-parity/CompletedDialogStandGuard.ps1 $GuardPath
    if($LASTEXITCODE -ne 0 -or $blob -ne $expected){throw 'Pinned session guard source changed'}
    [pscustomobject]@{Commit='438ee5392d9394294ae77020039fe8a1b55f81d8';
        GitBlob=$blob;RawSha256=(Get-FileHash -LiteralPath $GuardPath).Hash}
}
