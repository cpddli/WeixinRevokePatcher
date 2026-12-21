# 重新编译 WeixinRevokePatcher.exe（需要 .NET Framework 4.x 自带的 csc.exe）
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root '..\dist\WeixinRevokePatcher.exe'
& $csc /nologo /target:winexe /platform:anycpu /out:$out `
    /win32manifest:"$root\app.manifest" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.dll `
    "$root\Program.cs"
