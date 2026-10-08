$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../b15-b18/GuiProof/Program.cs'))
$body = [IO.File]::ReadAllText($source)
$anchor = '{ windows.Add(window); window.Show(); await UntilAsync(() => window.IsLoaded && new WindowInteropHelper(window).Handle != 0); }'
if (($body.Split(@($anchor), [StringSplitOptions]::None)).Count -ne 2) { throw 'Existing ShowAsync seam changed; review required.' }
$replacement = '{ windows.Add(window); window.Show(); await UntilAsync(() => window.IsLoaded && new WindowInteropHelper(window).Handle != 0); await DocView.UiUnification.Probe.Launcher.CaptureOwnedAsync(window); }'
$destination = Join-Path $PSScriptRoot 'Generated'
[IO.Directory]::CreateDirectory($destination) | Out-Null
[IO.File]::WriteAllText((Join-Path $destination 'Program.cs'), $body.Replace($anchor, $replacement), (New-Object Text.UTF8Encoding($false)))
