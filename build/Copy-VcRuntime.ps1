# パート分離の AI 実行部品（ONNX Runtime）が使う Microsoft Visual C++ ランタイムの DLL を、発行フォルダ（アプリのフォルダ）に入れる。
# リリースのワークフロー（.github/workflows/release.yml）から呼ぶ。
#
# 理由: ONNX Runtime は msvcp140.dll などを PC から読み込む。PC の Visual C++ ランタイムが古いと、
#       AI を読み込んだ瞬間にアプリごと落ちる（v0.7.0 で発生）。Microsoft が認める「アプリのフォルダへの同梱」で、
#       PC 側の版に左右されないようにする（アプリのフォルダの DLL が先に読み込まれる）。
#
# 取得元: GitHub Actions の Windows ランナーに入っている Visual Studio の再頒布用フォルダ
#        （VC\Redist\MSVC\<版>\x64\Microsoft.VC*.CRT）。いちばん新しい版を使う。
#
# 使い方: pwsh build/Copy-VcRuntime.ps1 -Destination publish [-MinimumVersion 14.44]
param(
    [Parameter(Mandatory = $true)][string]$Destination,
    # ONNX Runtime を作ったコンパイラーの版（onnxruntime.dll のリンカー版）以上が必要
    [Version]$MinimumVersion = '14.44'
)

$ErrorActionPreference = 'Stop'

# 入れる DLL（onnxruntime.dll が読み込むもの）
$names = @('msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll')

# Visual Studio の場所を探す（vswhere が無ければ既定の場所を探す）
$roots = @()
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path $vswhere) {
    $roots += & $vswhere -all -products * -property installationPath
}
$roots += Get-ChildItem -Directory -Path (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\*\*') -ErrorAction SilentlyContinue | ForEach-Object FullName

# 再頒布用フォルダ（x64 の CRT）を集め、msvcp140.dll の版がいちばん新しいものを選ぶ
$candidates = foreach ($root in ($roots | Select-Object -Unique)) {
    Get-ChildItem -Directory -Path (Join-Path $root 'VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT') -ErrorAction SilentlyContinue |
        Where-Object { Test-Path (Join-Path $_.FullName 'msvcp140.dll') } |
        ForEach-Object {
            $info = (Get-Item (Join-Path $_.FullName 'msvcp140.dll')).VersionInfo
            [pscustomobject]@{
                Folder  = $_.FullName
                Version = [Version]::new($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart)
            }
        }
}

$best = $candidates | Sort-Object Version -Descending | Select-Object -First 1
if (-not $best) { throw 'Visual C++ ランタイムの再頒布用フォルダが見つかりません（VC\Redist\MSVC\...\x64\Microsoft.VC*.CRT）。' }
if ($best.Version -lt $MinimumVersion) { throw "Visual C++ ランタイムが古すぎます: $($best.Version)（必要 $MinimumVersion 以上）。$($best.Folder)" }

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
foreach ($name in $names) {
    $source = Join-Path $best.Folder $name
    if (-not (Test-Path $source)) { throw "見つかりません: $source" }
    Copy-Item -Path $source -Destination (Join-Path $Destination $name) -Force
}

Write-Host "Visual C++ ランタイム $($best.Version) を入れました: $($names -join ', ')（$($best.Folder)）"
