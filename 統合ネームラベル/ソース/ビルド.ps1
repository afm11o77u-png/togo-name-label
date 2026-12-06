# 統合ネームラベル — NuGet 復元込みの再現可能ビルド（UnifiedLabels.csproj と整合）
$ErrorActionPreference = 'Stop'
$baseDir = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $PSScriptRoot 'UnifiedLabels.csproj'

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($found) { return $found }
        # VS 2026（18）Insiders／Preview はプレリリース扱いのため、見つからない場合のみ -prerelease で再検索
        $found = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($found) { return $found }
    }
    foreach ($candidate in @(
            "${env:ProgramFiles}\Microsoft Visual Studio\18\Insiders\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\18\Professional\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
            "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\MSBuild.exe"
        )) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    return $null
}

# 版はビルド日時から自動で付ける（例 2026.1128.1746）。リリースのタグは v + この値。
# 月日・時分は数値化する（0105 → 105）。アプリ内の版比較と更新.bat の読み取りも同じ表記。
$now = Get-Date
$version = '{0}.{1}.{2}' -f $now.Year, [int]$now.ToString('MMdd'), [int]$now.ToString('HHmm')
$versionFile = Join-Path $PSScriptRoot 'VersionInfo.g.cs'
$versionSource = @(
    'using System.Reflection;',
    "[assembly: AssemblyVersion(`"$version.0`")]",
    "[assembly: AssemblyFileVersion(`"$version.0`")]"
) -join "`r`n"
Set-Content -LiteralPath $versionFile -Value $versionSource -Encoding ASCII
Write-Host "版: v$version"

$msbuild = Find-MSBuild
if (-not $msbuild) {
    throw 'MSBuild が見つかりません。Visual Studio または Build Tools（.NET desktop build tools）を入れてください。'
}

Write-Host "MSBuild: $msbuild"
# packages.lock.json で ZXing.Net 0.16.10 を固定（勝手に追従させない）
& $msbuild $proj /t:Restore /p:Configuration=Release /p:RestoreLockedMode=true /v:m
if ($LASTEXITCODE -ne 0) { throw 'NuGet 復元に失敗しました。' }

& $msbuild $proj /t:Rebuild /p:Configuration=Release /p:RestoreLockedMode=true /v:m
if ($LASTEXITCODE -ne 0) { throw 'ビルドに失敗しました。' }

$exe = Join-Path $baseDir '統合ネームラベル.exe'
if (!(Test-Path -LiteralPath $exe)) { throw "出力が見つかりません: $exe" }
$config = Join-Path $baseDir '統合ネームラベル.exe.config'
if (!(Test-Path -LiteralPath $config)) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'App.config') -Destination $config
}
$zxing = Join-Path $baseDir 'zxing.dll'
if (!(Test-Path -LiteralPath $zxing)) { throw 'zxing.dll が出力フォルダーにありません（ZXing.Net 参照を確認）。' }

Write-Host "ビルド完了: ${exe}（v${version}）"
