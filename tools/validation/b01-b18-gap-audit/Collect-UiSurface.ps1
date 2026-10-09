<#
.SYNOPSIS
Indexes explicit visual, binding, state and lifetime source anchors for each concrete view.
.DESCRIPTION
Reads only pinned tracked C# and a private inventory. Matches are source anchors,
not runtime or completeness evidence. Partial files are included by type-name prefix.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$inventory=Get-Content -LiteralPath (Join-Path $EvidenceDirectory 'inventory.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$files=@(& git -C $root ls-files -- src/DocView.Presentation.Wpf)
if($LASTEXITCODE -ne 0){throw 'Source index unavailable'}
$patterns=[ordered]@{
 Fields='new (TextBox|ComboBox|DatePicker|CheckBox|DataGrid|TreeView)|FeatureUi\.(Input|Grid|Choice)|AccessibleRow|Header =|Header='
 Actions='Click\s*\+=|CommandBinding|FeatureUi\.Button|Command\s*=|\.Command|Item\('
 Bindings='SetBinding|new Binding|ItemsSource\s*=|SelectionChanged|SelectedItem|DataContext\s*='
 States='IsEnabled\s*=|CanExecute|IsBusy|IsDirty|Visibility\s*=|Status|HasMore|Selected.*null'
 Keyboard='IsDefault|IsCancel|TabIndex|KeyDown|InputBindings|Keyboard\.Focus|\.Focus\(|LabeledBy|AutomationProperties'
 Layout='Width\s*=|Height\s*=|ScrollViewer|GridSplitter|DockPanel|WrapPanel|Virtualiz|Stretch|MinWidth|MinHeight'
 Lifetime='Loaded\s*\+=|Closed\s*\+=|Closing\s*\+=|OnClosing|Dispose|Cancel|release'
}
$views=@(foreach($view in $inventory.Windows){
 $directory=[IO.Path]::GetDirectoryName($view.Path).Replace('\','/')
 $typeFiles=@($files|Where-Object {$_ -eq $view.Path -or ($_ -like ($directory+'/'+$view.Class+'.*.cs'))})
 $facets=[ordered]@{}
 foreach($facet in $patterns.Keys){
  $matches=@(foreach($file in $typeFiles){$lines=[IO.File]::ReadAllLines((Join-Path $root $file));for($i=0;$i -lt $lines.Length;$i++){
   if($lines[$i] -match $patterns[$facet]){[ordered]@{Path=$file;Line=($i+1);Text=$lines[$i].Trim()}}
  }})
  $facets[$facet]=[ordered]@{MatchCount=$matches.Count;Anchors=@($matches|Select-Object -First 10);Truncated=($matches.Count -gt 10)}
 }
 [ordered]@{Class=$view.Class;Path=$view.Path;Line=$view.Line;SourceFiles=$typeFiles;Facets=$facets;Depth='STATIC_SURFACE_INDEX_NOT_NATIVE_STATE_PROOF'}
})
[IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'ui-surface.json'),($views|ConvertTo-Json -Depth 12),(New-Object Text.UTF8Encoding($false)))
[pscustomobject]@{ViewCount=$views.Count;Depth='STATIC_SURFACE_INDEX_NOT_NATIVE_STATE_PROOF'}
