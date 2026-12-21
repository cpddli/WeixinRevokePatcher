# Rebuild WeixinRevokePatcher.exe (requires csc.exe from .NET Framework 4.x)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Split-Path -Parent (Split-Path -Parent $root)
$out = Join-Path $outDir 'WeixinRevokePatcher.exe'
& $csc /nologo /codepage:65001 /target:winexe /platform:anycpu /out:$out `
    /win32manifest:"$root\app.manifest" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll /r:System.Web.Extensions.dll `
    "$root\Program.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item -LiteralPath (Join-Path $root 'legacy-rules.json') -Destination (Join-Path $outDir 'legacy-rules.json') -Force
