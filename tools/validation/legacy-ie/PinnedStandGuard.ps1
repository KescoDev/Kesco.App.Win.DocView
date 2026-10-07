<# Read-only source pin. Git normalization permits LF/CRLF checkouts of the same
accepted guard, while any canonical source change remains a pre-launch denial. #>
function Assert-LegacyIeGuardPin([string]$Repository,[string]$GuardPath){
    $expected='d2f8c0912d4bde3e2dd7586e306fb7b89a6f76ea'
    $blob=git -C $Repository hash-object --path=tools/validation/ui-parity/CompletedDialogStandGuard.ps1 $GuardPath
    if($LASTEXITCODE -ne 0 -or $blob -ne $expected){throw 'Pinned session guard source changed'}
    [pscustomobject]@{Commit='e5e900b341487aa2ff5dfb33573188902b599686';
        GitBlob=$blob;RawSha256=(Get-FileHash -LiteralPath $GuardPath).Hash}
}
