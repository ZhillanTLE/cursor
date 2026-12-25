# Builds and starts the app page: http://localhost:4747
$root = $PSScriptRoot
New-Item -ItemType Directory -Force "$root\bin" | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /unsafe /out:"$root\bin\CatDemo.exe" "$root\src\Canvas.cs" "$root\src\Style.cs" "$root\src\CatRenderer.cs" "$root\src\Brain.cs" "$root\src\Preview.cs" "$root\src\Demo.cs"
if ($LASTEXITCODE -eq 0) { & "$root\bin\CatDemo.exe" }
