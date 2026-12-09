# ============================================================================
#  VTZ Start - gera o instalador offline dist\VTZStart-Setup.exe
#  Todos os arquivos do app vao DENTRO do .exe (recurso VTZPayload.zip).
#  Usa so o que ja vem no Windows: csc.exe do .NET Framework 4.8.
# ============================================================================
param([string]$Version = "1.0.0")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
if (-not (Test-Path (Join-Path $dist 'VTZStart.exe'))) { throw "dist\VTZStart.exe nao encontrado. Rode build.bat primeiro." }

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path (Join-Path $fw 'csc.exe'))) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$wpf = Join-Path $fw 'WPF'

# 1. pacote com os arquivos do app
$work = Join-Path $env:TEMP ("vtzsetup-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$stage = Join-Path $work 'payload'
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item (Join-Path $dist 'VTZStart.exe') $stage
foreach ($f in 'restaurar-menu-nativo.bat', 'LEIA-ME.md') { if (Test-Path (Join-Path $dist $f)) { Copy-Item (Join-Path $dist $f) $stage } }
foreach ($d in 'assets', 'LICENSES') { Copy-Item (Join-Path $dist $d) (Join-Path $stage $d) -Recurse }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $work 'VTZPayload.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)

# 2. compila o instalador com o pacote embutido
$out = Join-Path $dist 'VTZStart-Setup.exe'
if (Test-Path $out) { Remove-Item $out -Force }
$cscArgs = @('/nologo', '/codepage:65001', '/target:winexe', '/optimize+', "/out:$out",
  ('/win32icon:' + (Join-Path $root 'assets\vtz.ico')), ('/win32manifest:' + (Join-Path $root 'installer\setup.manifest')),
  ('/resource:' + $zip + ',VTZPayload.zip'), ('/resource:' + (Join-Path $root 'assets\vtz-256.png') + ',logo.png'),
  '/r:System.dll', '/r:System.Core.dll', '/r:Microsoft.CSharp.dll', '/r:System.Xaml.dll', '/r:System.Drawing.dll',
  '/r:System.Windows.Forms.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
  ('/r:' + (Join-Path $wpf 'WindowsBase.dll')), ('/r:' + (Join-Path $wpf 'PresentationCore.dll')), ('/r:' + (Join-Path $wpf 'PresentationFramework.dll')),
  (Join-Path $root 'installer\Setup.cs'))
& (Join-Path $fw 'csc.exe') @cscArgs
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $out)) { throw "Falha ao compilar o instalador (codigo $LASTEXITCODE)." }
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
$mb = [math]::Round((Get-Item $out).Length / 1MB, 2)
Write-Host ""
Write-Host "  [OK] $out ($mb MB, offline)" -ForegroundColor Green
