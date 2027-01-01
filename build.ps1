param(
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "Не найден компилятор: $csc" }

$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw 'Нет исходников в src' }

# версия берётся из src\Program.cs — имя exe всегда содержит версию: PhotoSorter_v2.5.0.exe
$version = '0.0.0'
$program = Join-Path $root 'src\Program.cs'
if (Test-Path -LiteralPath $program) {
    $text = [System.IO.File]::ReadAllText($program)
    $m = [regex]::Match($text, 'AssemblyVersion\("(\d+\.\d+\.\d+)')
    if ($m.Success) { $version = $m.Groups[1].Value }
}

$out = Join-Path $root ("PhotoSorter_v{0}.exe" -f $version)
$icon = Join-Path $root 'app.ico'

$refs = @(
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:Microsoft.CSharp.dll'
)

$args = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/langversion:5', "/out:$out")
if (Test-Path -LiteralPath $icon) { $args += "/win32icon:$icon" }
$args += $refs
$args += $sources

$output = & $csc $args 2>&1
if (-not $Quiet) { $output | ForEach-Object { Write-Host $_ } }
if ($LASTEXITCODE -ne 0) { throw "Компиляция не удалась (код $LASTEXITCODE)" }

$exe = Get-Item -LiteralPath $out
Write-Host ("OK: {0}  {1:N0} КБ" -f $exe.FullName, ($exe.Length / 1KB))
