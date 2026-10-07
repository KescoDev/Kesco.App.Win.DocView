<# Exact committed source is mandatory; tool changes cannot borrow a previous test SHA. #>
function Assert-DocViewValidationSource {
    param([Parameter(Mandatory)][string]$Repository,[Parameter(Mandatory)][string]$ExpectedSourceSha)
    if($ExpectedSourceSha -notmatch '^[0-9a-f]{40}$'){throw 'Explicit full source SHA required'}
    $actual=git -C $Repository rev-parse HEAD
    if($LASTEXITCODE -ne 0 -or $actual -ne $ExpectedSourceSha){throw 'Validation source SHA mismatch'}
    $dirty=@(git -C $Repository status --porcelain --untracked-files=all)
    if($LASTEXITCODE -ne 0 -or $dirty.Count){throw 'Validation requires a clean committed worktree'}
    [pscustomobject]@{SourceSha=$actual;SourceTree=(git -C $Repository rev-parse 'HEAD^{tree}');Clean=$true}
}
