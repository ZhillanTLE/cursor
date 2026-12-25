# Builds bin\CatCursor.exe with the C# compiler that ships with Windows. Nothing to install.
$root = $PSScriptRoot
New-Item -ItemType Directory -Force "$root\bin" | Out-Null
$src = 'Canvas', 'Style', 'CatRenderer', 'Brain', 'Preview', 'Native', 'Program' | ForEach-Object { "$root\src\$_.cs" }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /unsafe /target:winexe /platform:x64 "/win32manifest:$root\src\app.manifest" "/out:$root\bin\CatCursor.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll $src
if ($LASTEXITCODE -eq 0) { "Built $root\bin\CatCursor.exe" }
exit $LASTEXITCODE
