<#
.SYNOPSIS
Publishes transient scenario JSON without excluding the independent supervisor.
.DESCRIPTION
Dot-source from scenario workers. Partial writes are allowed: the supervisor's
bounded reader skips incomplete JSON and reads the next version. No shared file
handle may prevent the worker from reporting progress or failure.
#>
function Write-DocViewScenarioJson([string]$Path,[object]$Value){
    $stream=$null;$writer=$null
    try{
        $stream=[IO.FileStream]::new($Path,[IO.FileMode]::Create,[IO.FileAccess]::Write,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        $writer=[IO.StreamWriter]::new($stream,[Text.UTF8Encoding]::new($true))
        $writer.Write(($Value | ConvertTo-Json -Depth 8));$writer.Flush()
    }finally{if($writer){$writer.Dispose()}elseif($stream){$stream.Dispose()}}
}
