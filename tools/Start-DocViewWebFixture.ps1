<#
.SYNOPSIS
Explicit loopback wire/runtime fixture for supervised B10 GUI, never a replacement for a production electronic form.
.DESCRIPTION
Run only as a scenario-owned helper process. The server has a 300-second lifetime, serves fixed synthetic HTML,
and records only request paths, never query strings, capabilities or document contents. /pending deliberately
withholds a response for at most 60 seconds to validate owner shutdown during browser network I/O.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateRange(1024,65535)][int]$Port,[Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

public static class DocViewWebFixture
{
    public static async Task RunAsync(int port, string directory)
    {
        Directory.CreateDirectory(directory);
        using (var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(300)))
        using (var listener = new HttpListener())
        {
            listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
            listener.Start();
            using (lifetime.Token.Register(() => listener.Stop()))
            {
                File.WriteAllText(Path.Combine(directory, "web-ready"), "ready");
                try
                {
                    while (!lifetime.IsCancellationRequested)
                    {
                        var context = await listener.GetContextAsync().ConfigureAwait(false);
                        string path = context.Request.Url.AbsolutePath;
                        File.AppendAllText(Path.Combine(directory, "web-paths.txt"), path + Environment.NewLine);
                        if (path == "/pending")
                        {
                            File.WriteAllText(Path.Combine(directory, "web-pending"), "request accepted");
                            await Task.Delay(TimeSpan.FromSeconds(60), lifetime.Token).ConfigureAwait(false);
                        }
                        string html = "<!doctype html><html lang='en'><meta charset='utf-8'><title>DocView Chromium runtime fixture</title>" +
                            "<body style='font:20px sans-serif;padding:32px;background:#eef4fc'><h1>DocView Chromium runtime fixture</h1>" +
                            "<p>TEST ONLY. Synthetic rendering and process lifetime checkpoint.</p>" +
                            "<input aria-label='Browser keyboard test' value='Chromium input'><p>No production form or database writes.</p></body></html>";
                        byte[] bytes = Encoding.UTF8.GetBytes(html);
                        context.Response.ContentType = "text/html; charset=utf-8";
                        context.Response.ContentLength64 = bytes.Length;
                        await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length, lifetime.Token).ConfigureAwait(false);
                        context.Response.Close();
                    }
                }
                catch (Exception) { if (!lifetime.IsCancellationRequested) throw; }
            }
        }
    }
}
'@
# This dedicated helper has no UI thread; its scenario supervisor owns and bounds the wait/process lifetime.
[DocViewWebFixture]::RunAsync($Port,[IO.Path]::GetFullPath($ArtifactDirectory)).GetAwaiter().GetResult()
