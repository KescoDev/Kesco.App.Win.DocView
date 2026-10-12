param([Parameter(Mandatory=$true)][string]$OutputCsv)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
Push-Location -LiteralPath $repo
try {
    # Never inspect the protected host. Only deadline declarations enter the inventory, not configuration values.
    $matches = & rg --json 'new CancellationTokenSource|CancelAfter\(|new DatabaseAwareDeadline|CommandTimeout|commandTimeout' src -g '*.cs' -g '!DocumentEditingHostService.cs'
    $rows = foreach ($line in $matches) {
        $entry = $line | ConvertFrom-Json
        if ($entry.type -ne 'match') { continue }
        $path = $entry.data.path.text.Replace('\','/')
        $code = $entry.data.lines.text.Trim()
        $disposition = 'REVIEW_REQUIRED: mixed operation; preserve user/lifetime/teardown cancellation'
        if ($code -match 'CreateLinkedTokenSource|new CancellationTokenSource\(\)|CancellationTokenSource lifetime|CancellationTokenSource readers' -and $code -notmatch 'CancelAfter') { $disposition = 'NO_AUTOMATIC_DEADLINE: linked caller/lifetime cancellation only' }
        elseif ($path -match '^src/DocView.DataAccess/SqlServer/') { $disposition = 'IMPLEMENTED: SQL120 command boundary and execution phase' }
        elseif ($path -match 'DatabaseAwareDeadline.cs|LegacyDatabaseConnections.cs') { $disposition = 'IMPLEMENTED: central policy/default' }
        elseif ($code -match 'new DatabaseAwareDeadline') { $disposition = 'IMPLEMENTED: non-SQL timer pauses across actual SQL' }
        elseif ($path -match 'SqlClientWorkstation.cs|ManagementConnectionEditor.cs') { $disposition = 'EXPLICIT_CONNECTION_OR_HEALTH_PROBE: not ordinary SQL execution budget' }
        elseif ($path -match 'EditingWorkerTransport|ProcessPageRenderer|Browser/|Printing/NativePrintProcess|Pdf24PrintAdapter|UdcCallbackInspector|StampBitmap|DomainAdministratorHost|ManagementPipe|WindowsLaunchIpc|LegacyCallbackReply|EwsMailboxClient|ExternalDirectoryAccess|IsolatedNetworkIncomingFileSource|FileMailAuditIntentStore|ProcessDocumentSaveFiles|ProcessDocumentSaveJournal|ProcessStandSaveCatalog|ProductionErrorEmailQueue') { $disposition = 'UNCHANGED_NON_SQL: codec/IPC/LDAP/EWS/SMB/local files/lifetime' }
        elseif ($path -match '^src/DocView.Application/(Work|Search|Signatures|Messages|Folders|DocumentLinks|Archive|CatalogBrowser|DocumentProperties|Notifications|ElectronicForms|Mail|DocumentSave|DocumentEditingSession)/|^src/DocView.Presentation.Core/(Search|Preferences|DocumentSave)/|SqlFaxMailResendMarker') { $disposition = 'A_HANDOFF_REQUIRED: DB-backed outer budget; use DatabaseAwareDeadline, retain caller token' }
        [pscustomobject]@{Path=$path;Line=$entry.data.line_number;Declaration=$code;Disposition=$disposition}
    }
    $rows | Export-Csv -LiteralPath $OutputCsv -NoTypeInformation -Encoding UTF8
    $rows | Group-Object Disposition | Select-Object Name,Count | Format-Table -AutoSize
}
finally { Pop-Location }
