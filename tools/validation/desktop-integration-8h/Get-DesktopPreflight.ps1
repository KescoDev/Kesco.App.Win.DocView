#requires -Version 5.1
<# Read-only source/build preflight. Never opens SQL, reports, printers, WMI or DS_buh; never writes registry or publishes. #>
[CmdletBinding()]
param([string]$ApplicationDirectory)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if(-not $ApplicationDirectory){$ApplicationDirectory=Join-Path $root 'src/DocView.Presentation.Wpf/bin/Release/net10.0-windows'}
$application=[IO.Path]::GetFullPath($ApplicationDirectory)
$key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('SOFTWARE\Kesco',$false)
try{
    $sources=foreach($name in @('DS_user','DS_doc','DS_person','DS_buh')){
        $registered=$key -and $key.GetValueNames().Contains($name)
        $kind=if($registered){$key.GetValueKind($name).ToString()}else{$null}
        $source=if($registered){'HKCU SOFTWARE/Kesco'}elseif([Environment]::GetEnvironmentVariable($name)){'Same-key environment'}else{'Missing'}
        [pscustomobject]@{Key=$name;Source=$source;RegistryType=$kind;Required=$name -in @('DS_user','DS_doc');ConnectionAttempted=$false;Deferred=$name -eq 'DS_buh'}
    }
    [pscustomobject]@{
        Scope='READ_ONLY_SOURCE_AND_FILES_NO_SQL_OR_DEVICE_PROBE'
        CurrentUserConfiguration=$true
        AppHost='DocView.exe'
        AppHostPresent=[IO.File]::Exists((Join-Path $application 'DocView.exe'))
        ImagingWorkerPresent=[IO.File]::Exists((Join-Path $application 'ImagingWorker/DocView.Imaging.Worker.exe'))
        DatabaseSources=@($sources)
        ReportConfiguration='Documents URLs.URL, original reporting-service row 12; read only on explicit form-print command'
        ReportProbeAttempted=$false
        NativeSubmissionOptIn=[Environment]::GetEnvironmentVariable('DOCVIEW_NATIVE_PRINT_ENABLED') -eq '1'
        UdcOptIn=[Environment]::GetEnvironmentVariable('DOCVIEW_NATIVE_UDC_ENABLED') -eq '1'
        FullPageCacheDefault='OFF'
        SchemaChecksDefault='OFF'
        PublicationCreated=$false
    } | ConvertTo-Json -Depth 5
}finally{if($key){$key.Dispose()}}
