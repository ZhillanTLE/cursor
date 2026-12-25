# Builds bin\CatCursor.exe with the C# compiler that ships with Windows, and hands a copy to the Tauri app.
$root = $PSScriptRoot
New-Item -ItemType Directory -Force "$root\bin", "$root\src-tauri\bin" | Out-Null
$src = 'Canvas', 'Style', 'CatRenderer', 'Brain', 'Preview', 'Native', 'Program' | ForEach-Object { "$root\src\$_.cs" }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /unsafe /target:winexe /platform:x64 "/win32icon:$root\src-tauri\icons\icon.ico" "/win32manifest:$root\src\app.manifest" "/out:$root\bin\CatCursor.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll $src
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item "$root\bin\CatCursor.exe" "$root\src-tauri\bin\CatCursor-x86_64-pc-windows-msvc.exe" -Force
"Built $root\bin\CatCursor.exe"
