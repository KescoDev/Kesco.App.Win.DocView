#requires -Version 5.1
# Writes review artifacts, never modifies the source files owned by B.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Set-Location -LiteralPath $root
$scratch=Join-Path ([IO.Path]::GetTempPath()) ('DocView-Logic09-handoff-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $scratch
$pins=[Collections.Generic.List[object]]::new()
function Patch-File($relative,$name,$replacements){
    $original=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $root $relative)
    $ending=if($original.Contains("`r`n")){"`r`n"}else{"`n"}
    $changed=$original
    $flat=@($replacements|ForEach-Object {$_})
    for($index=0;$index -lt $flat.Count;$index+=2){
        $before=[string]$flat[$index];$after=([string]$flat[$index+1]).Replace("`r`n","`n").Replace("`n",$ending)
        if(-not $changed.Contains($before)){throw ('EXACT_CONTEXT_MISSING '+$relative)}
        $changed=$changed.Replace($before,$after)
    }
    $target=Join-Path $scratch $name
    [IO.File]::WriteAllText($target,$changed,[Text.UTF8Encoding]::new($false))
    $diff=@(& git -c core.quotePath=false diff --no-index -- $relative $target)
    if($LASTEXITCODE -ne 1){throw ('EXPECTED_ONE_PATCH '+$relative)}
    $body=@('diff --git a/'+$relative+' b/'+$relative)
    $body+=@($diff|Select-Object -Skip 1|ForEach-Object {if($_ -like '+++ *'){'+++ b/'+$relative}else{$_}})
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot ($name+'.patch')),([string]::Join($ending,$body)+$ending),[Text.UTF8Encoding]::new($false))
    $blob=(& git rev-parse ('HEAD:'+$relative)).Trim()
    $pins.Add([pscustomobject]@{Path=$relative;BaseBlob=$blob;Patch=$name+'.patch';Applied=$false})
}
try{
    Patch-File 'src/DocView.Presentation.Wpf/MainWindow/MainWindow.Layout.cs' 'main-menu' @(
        @('        Item(doc, "Проверить незавершённые сохранения…",',('        Item(doc, "Сканировать в текущий документ…", "Menu.ScannerAdd", featureEntries?.ScannerAdd is null ? null : OpenNativeScannerAddAsync);' + "`n" + '        Item(doc, "Проверить незавершённые сохранения…",')),
        @('        Item(settings, "Настройка колонок…", "Menu.Columns", OpenColumnsAsync);',('        Item(settings, "Настройка колонок…", "Menu.Columns", OpenColumnsAsync);' + "`n" + '        Item(settings, "Сбросить колонки…", "Menu.ResetColumns", ResetNativeDocumentColumnsAsync);')),
        @('        var help = Group("?", "Menu.Help");',('        var help = Group("?", "Menu.Help");' + "`n" + '        Item(help, "Справка…", "Menu.LegacyHelp", featureEntries?.NativeHelp is null ? null : OpenNativeHelpAsync);'))
    )
    Patch-File 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.Menus.cs' 'selection-menu' @(
        @('        ViewAction("Обновить отображение",',('        ViewAction("Масштаб по выделению", "Editor.Menu.ZoomSelection", _ => editor.FitSelectionCommand.ExecuteAsync(fragment), () => fragment is not null && editor.FitSelectionCommand.CanExecute(fragment));' + "`n" + '        if (nativeSelectionSave is not null) ViewAction("Сохранить выделенный фрагмент…", "Editor.Menu.SaveFragment", async token =>' + "`n" + '        {' + "`n" + '            if (fragment is not { } captured) return;' + "`n" + '            var expected = editor.CaptureArchiveCopy(false);' + "`n" + '            if (expected.Revision != captured.Revision) throw new DocView.Application.DocumentSaveOperationException(DocView.Domain.DocumentSaveIssue.Conflict);' + "`n" + '            var choice = new DocumentSaveSelection(editor.State!.Graph.Format, [captured.Page], [], Fragment: captured.SourceBounds);' + "`n" + '            await nativeSelectionSave(editor, expected, choice, token);' + "`n" + '        }, () => editor.CanEdit && fragment is not null);' + "`n" + '        ViewAction("Обновить отображение",'))
    )
    Patch-File 'src/DocView.Presentation.Wpf/MainWindow/MainWindow.cs' 'main-help-key' @(
        @('            if (e.Key == Key.F5)',('            if (e.Key == Key.F1 && featureEntries?.NativeHelp is not null) { e.Handled = true; await RunAsync(OpenNativeHelpAsync); return; }' + "`n" + '            if (e.Key == Key.F5)'))
    )
    Patch-File 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorSurface.cs' 'selection-surface-api' @(
        @('internal sealed partial class DocumentEditorSurface',('internal sealed partial class DocumentEditorSurface')),
        @('        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativePrint = null)',('        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativePrint = null,' + "`n" + '        Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocView.Domain.DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave = null)')),
        @('        this.editor = editor;',('        this.nativeSelectionSave = nativeSelectionSave;' + "`n" + '        this.editor = editor;')),
        @('    internal DocumentEditorSurface(',('    private readonly Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocView.Domain.DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave;' + "`n" + '    internal DocumentEditorSurface('))
    )
    Patch-File 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditorWindow.cs' 'selection-window-api' @(
        @('        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativePrint = null)',('        Func<DocumentEditorViewModel, bool, CancellationToken, Task>? nativePrint = null,' + "`n" + '        Func<DocumentEditorViewModel, EditorArchiveCopyCapture, DocView.Domain.DocumentSaveSelection, CancellationToken, Task>? nativeSelectionSave = null)')),
        @('physicalDisplay, nativeSaveAs, nativeDownload, nativeMail, nativePrint);',('physicalDisplay, nativeSaveAs, nativeDownload, nativeMail, nativePrint, nativeSelectionSave);'))
    )
    Patch-File 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditingRuntime.Views.cs' 'selection-window-composition-A' @(
        @('                nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(window ?? applicationOwner!, editor, selected, ct))',('                nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(window ?? applicationOwner!, editor, selected, ct),' + "`n" + '                nativeSelectionSave is null ? null : (editor, capture, selection, ct) => nativeSelectionSave(window ?? applicationOwner!, editor, capture, selection, ct))'))
    )
    Patch-File 'src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditingRuntime.Embedded.cs' 'selection-embedded-composition-A' @(
        @('        nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(applicationOwner!, editor, selected, ct));',('        nativeEditorPrint is null ? null : (editor, selected, ct) => nativeEditorPrint(applicationOwner!, editor, selected, ct),' + "`n" + '        nativeSelectionSave is null ? null : (editor, capture, selection, ct) => nativeSelectionSave(applicationOwner!, editor, capture, selection, ct));'))
    )
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'patch-pins.json'),($pins|ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
    Write-Output ('Prepared exact unapplied patches: '+$pins.Count)
}finally{
    $resolved=[IO.Path]::GetFullPath($scratch)
    if(-not $resolved.StartsWith([IO.Path]::GetTempPath().TrimEnd('\')+'\DocView-Logic09-handoff-',[StringComparison]::OrdinalIgnoreCase)){throw 'OWN_CLEANUP_PATH_MISMATCH'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
