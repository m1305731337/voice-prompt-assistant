param([string]$OutputPath = (Join-Path $PSScriptRoot '语音提示词助手.exe'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = [IO.Path]::GetFullPath($OutputPath)
$sources = @(Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName)
$references = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
    'System.Net.Http.dll', 'System.Web.Extensions.dll', 'System.Security.dll',
    'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Xml.dll', 'UIAutomationClient.dll',
    'UIAutomationTypes.dll', 'WindowsBase.dll')
$framework = Split-Path $compiler
$arguments = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    "/out:$output", "/lib:$framework\WPF", "/win32icon:$(Join-Path $PSScriptRoot 'assets/paper-book.ico')")
foreach ($reference in $references) { $arguments += "/reference:$reference" }
& $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw '构建失败，请检查编译器输出。' }
Write-Output $output
