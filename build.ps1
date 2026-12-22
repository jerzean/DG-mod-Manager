$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.x C# compiler was not found.' }
    New-Item -ItemType Directory -Force dist\v0.2.2 | Out-Null
    $references = @('/r:System.dll', '/r:System.Core.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:System.Web.Extensions.dll')
    & $compiler /nologo /target:exe /platform:x64 /optimize+ /out:dist\Manager.Tests.exe @references /resource:resources\SixPlayers.lua,SixPlayers.lua src\Core.cs src\GameBuild.cs src\Compatibility.cs tests\Tests.cs tests\CompatibilityTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & .\dist\Manager.Tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Behavioral tests failed.' }
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /win32manifest:src\app.manifest /out:dist\v0.2.2\DumpsterGang-ModManager.exe @references /r:System.Drawing.dll /r:System.Windows.Forms.dll /resource:resources\loader.zip,loader.zip /resource:resources\api.zip,api.zip /resource:resources\SixPlayers.lua,SixPlayers.lua src\Core.cs src\GameBuild.cs src\Compatibility.cs src\Program.cs
    if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed.' }
    Write-Host 'Built dist\v0.2.2\DumpsterGang-ModManager.exe'
} finally { Pop-Location }
