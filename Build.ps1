$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$source = Join-Path $PSScriptRoot 'src'
$outputDir = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$exe = Join-Path $outputDir 'TobiiCenterFix.exe'
$wpf = Join-Path (Split-Path $compiler) 'WPF'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /win32manifest:"$source\launcher.manifest" /out:"$exe" /reference:System.Management.dll /reference:System.ServiceProcess.dll /lib:"$wpf" /reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll "$source\TobiiCenterFix.cs" "$source\CenterFixWindow.cs"
if ($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed.' }
Compress-Archive -LiteralPath $exe -DestinationPath (Join-Path $outputDir 'TobiiCenterFix.zip') -Force
