#Requires -Version 5.1
#Requires -RunAsAdministrator
<#
.SYNOPSIS
Creates the dedicated DocView save-simulator SMB share on this Windows stand.
.DESCRIPTION
Run explicitly in elevated Windows PowerShell. This is infrastructure setup,
not an application save or production adapter. Shares only an isolated directory,
never the legacy checkout or the original fixture archive. Requires the existing
SMB2/3 server; does not enable SMB1, install components or change the firewall.
The share and NTFS ACL grant the invoking account Modify/Change and local
administrators/SYSTEM administration. Repeated setup refuses foreign paths/data.
No passwords, user names or connection strings are written to its receipt.
#>
[CmdletBinding(SupportsShouldProcess)]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$shareName = 'DocViewMigration_SaveSim'
$standPath = [IO.Path]::GetFullPath('C:\docView_migration\TestArchive\SmbSaveSimulator')
$markerText = 'DOCVIEW-SMB-SAVE-SIM-v1'
$markerPath = Join-Path $standPath '.docview-smb-stand'

if ((Get-Service -Name LanmanServer).Status -ne 'Running' -or -not (Get-SmbServerConfiguration).EnableSMB2Protocol) {
    throw 'The existing SMB2/3 server must be running; no protocol or service changes were made.'
}

# A junction in any existing ancestor must not redirect setup/ACL changes outside the named stand directory.
for ($ancestor = $standPath; $ancestor; $ancestor = [IO.Path]::GetDirectoryName($ancestor.TrimEnd('\'))) {
    if (Test-Path -LiteralPath $ancestor) {
        if (((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw 'A reparse point redirects the dedicated stand path; setup refused.'
        }
    }
    if ($ancestor -eq [IO.Path]::GetPathRoot($standPath)) { break }
}

$existing = Get-SmbShare -Name $shareName -ErrorAction SilentlyContinue
if ($existing -and [IO.Path]::GetFullPath($existing.Path) -ne $standPath) {
    throw 'The requested share name is already assigned to another path.'
}
if (Test-Path -LiteralPath $standPath) {
    if (-not (Test-Path -LiteralPath $markerPath -PathType Leaf) -or
        [IO.File]::ReadAllText($markerPath) -cne $markerText) {
        throw 'The existing directory is not owned by this DocView simulator setup.'
    }
}
if (-not $PSCmdlet.ShouldProcess($standPath, 'Create or verify isolated DocView simulator directory and SMB share')) { return }

$current = [Security.Principal.WindowsIdentity]::GetCurrent()
try {
$administrators = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
$system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
$administratorsName = $administrators.Translate([Security.Principal.NTAccount]).Value

if (-not (Test-Path -LiteralPath $standPath)) {
    $null = [IO.Directory]::CreateDirectory($standPath)
    $markerStream = [IO.File]::Open($markerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $markerBytes = [Text.Encoding]::UTF8.GetBytes($markerText)
        $markerStream.Write($markerBytes, 0, $markerBytes.Length)
        $markerStream.Flush($true)
    } finally { $markerStream.Dispose() }
}

$acl = [Security.AccessControl.DirectorySecurity]::new()
$acl.SetAccessRuleProtection($true, $false)
$inherit = [Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [Security.AccessControl.InheritanceFlags]::ObjectInherit
foreach ($identity in @($administrators, $system)) {
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($identity,
        [Security.AccessControl.FileSystemRights]::FullControl, $inherit,
        [Security.AccessControl.PropagationFlags]::None, [Security.AccessControl.AccessControlType]::Allow))
}
$acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($current.User,
    [Security.AccessControl.FileSystemRights]::Modify, $inherit,
    [Security.AccessControl.PropagationFlags]::None, [Security.AccessControl.AccessControlType]::Allow))
[IO.Directory]::SetAccessControl($standPath, $acl)

if (-not $existing) {
    $null = New-SmbShare -Name $shareName -Path $standPath -FullAccess $administratorsName -ChangeAccess $current.Name -EncryptData $true -FolderEnumerationMode AccessBased
}
# Verify exact effective grants without silently broadening an existing share on a repeated run.
$userGrant = $false
$adminGrant = $false
foreach ($entry in @(Get-SmbShareAccess -Name $shareName)) {
    $entrySid = [Security.Principal.NTAccount]::new($entry.AccountName).Translate([Security.Principal.SecurityIdentifier])
    if ($entry.AccessControlType -ne 'Allow' -or $entrySid.Value -notin @($administrators.Value, $current.User.Value)) {
        throw 'Share permissions differ from the dedicated stand contract; share permissions were not broadened.'
    }
    if ($entrySid.Value -eq $current.User.Value -and $entry.AccessRight -in @('Change', 'Full')) { $userGrant = $true }
    if ($entrySid.Value -eq $administrators.Value -and $entry.AccessRight -eq 'Full') { $adminGrant = $true }
}
if (-not $userGrant -or -not $adminGrant) { throw 'Expected invoking-user Change and administrators Full grants were not confirmed.' }
if (-not (Get-SmbShare -Name $shareName).EncryptData) { throw 'Share does not enforce the expected stand encryption policy.' }

[pscustomobject]@{
    Configured = $true
    Share = $shareName
    Path = $standPath
    Unc = '\\localhost\' + $shareName
    UncIoVerified = $false
    ProductionParity = $false
}
} finally { $current.Dispose() }
