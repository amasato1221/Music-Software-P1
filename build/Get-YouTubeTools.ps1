# YouTube 取り込みで使うツール（yt-dlp・ffmpeg・Deno）を公式の配布元から取得し、ハッシュを確かめて
# 発行フォルダの tools\ に置く。リリースのワークフロー（.github/workflows/release.yml）から呼ぶ。
#
#   tools\yt-dlp\yt-dlp.exe   … yt-dlp 最新版（Unlicense）          https://github.com/yt-dlp/yt-dlp
#   tools\ffmpeg\*.exe, *.dll … FFmpeg LGPL 版（共有ライブラリ版）  https://github.com/BtbN/FFmpeg-Builds
#   tools\deno\deno.exe       … Deno 最新版（MIT）                   https://github.com/denoland/deno
#
# 使い方: pwsh build/Get-YouTubeTools.ps1 -Destination publish/tools [-FfmpegBranch 9.1]
param(
    [Parameter(Mandatory = $true)][string]$Destination,
    # FFmpeg のリリース系列。BtbN の配布から消えたら新しい系列（例 9.2）に変える
    [string]$FfmpegBranch = '9.1'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$work = Join-Path ([IO.Path]::GetTempPath()) ("yt-tools-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $Destination, $work | Out-Null

# 文字として取得する（配布ファイルはバイト列で返るため変換する）
function Get-Text([string]$Url) {
    $content = (Invoke-WebRequest -Uri $Url).Content
    if ($content -is [byte[]]) { return [Text.Encoding]::UTF8.GetString($content) }
    return [string]$content
}

# チェックサムの一覧（「ハッシュ  ファイル名」の行）から、そのファイルのハッシュを取り出す
function Get-ListedHash([string]$Url, [string]$Name) {
    foreach ($line in (Get-Text $Url) -split "`n") {
        $parts = $line.Trim() -split '\s+'
        if ($parts.Count -ge 2 -and $parts[-1].TrimStart('*') -eq $Name) { return $parts[0] }
    }
    throw "チェックサムが見つかりません: $Name（$Url）"
}

# ダウンロードしてハッシュ（SHA-256）を確かめる。違えば止める
function Save-Verified([string]$Url, [string]$OutFile, [string]$Expected) {
    Invoke-WebRequest -Uri $Url -OutFile $OutFile
    $actual = (Get-FileHash -Path $OutFile -Algorithm SHA256).Hash
    if ($actual -ne $Expected.Trim().ToUpperInvariant()) { throw "ハッシュが一致しません: $Url" }
    Write-Host "取得: $Url"
}

try {
    # ── yt-dlp ──
    $ytDir = Join-Path $Destination 'yt-dlp'
    New-Item -ItemType Directory -Force -Path $ytDir | Out-Null
    $ytBase = 'https://github.com/yt-dlp/yt-dlp/releases/latest/download'
    Save-Verified "$ytBase/yt-dlp.exe" (Join-Path $ytDir 'yt-dlp.exe') (Get-ListedHash "$ytBase/SHA2-256SUMS" 'yt-dlp.exe')
    Get-Text 'https://raw.githubusercontent.com/yt-dlp/yt-dlp/master/LICENSE' | Set-Content (Join-Path $ytDir 'LICENSE.txt') -Encoding utf8

    # ── FFmpeg（LGPL・共有ライブラリ版。ffplay は使わないので入れない）──
    $ffName = "ffmpeg-n$FfmpegBranch-latest-win64-lgpl-shared-$FfmpegBranch"
    $ffBase = 'https://github.com/BtbN/FFmpeg-Builds/releases/download/latest'
    $ffZip = Join-Path $work "$ffName.zip"
    Save-Verified "$ffBase/$ffName.zip" $ffZip (Get-ListedHash "$ffBase/checksums.sha256" "$ffName.zip")
    Expand-Archive -Path $ffZip -DestinationPath $work -Force
    $ffDir = Join-Path $Destination 'ffmpeg'
    New-Item -ItemType Directory -Force -Path $ffDir | Out-Null
    Get-ChildItem -Path (Join-Path $work "$ffName/bin") -File | Where-Object { $_.Name -ne 'ffplay.exe' } | Copy-Item -Destination $ffDir
    Copy-Item -Path (Join-Path $work "$ffName/LICENSE.txt") -Destination (Join-Path $ffDir 'LICENSE.txt')

    # ── Deno ──
    $dnBase = 'https://github.com/denoland/deno/releases/latest/download'
    $dnZip = Join-Path $work 'deno.zip'
    $dnSum = [regex]::Match((Get-Text "$dnBase/deno-x86_64-pc-windows-msvc.zip.sha256sum"), '[0-9A-Fa-f]{64}').Value
    if (-not $dnSum) { throw 'Deno のチェックサムが読めません' }
    Save-Verified "$dnBase/deno-x86_64-pc-windows-msvc.zip" $dnZip $dnSum
    $dnDir = Join-Path $Destination 'deno'
    Expand-Archive -Path $dnZip -DestinationPath $dnDir -Force
    Get-Text 'https://raw.githubusercontent.com/denoland/deno/main/LICENSE.md' | Set-Content (Join-Path $dnDir 'LICENSE.md') -Encoding utf8

    # ── 第三者ソフトウェアの表示 ──
    Copy-Item -Path (Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES-tools.txt') -Destination (Join-Path $Destination 'THIRD-PARTY-NOTICES.txt')

    # ── 置けたか確かめる（Windows では実際に起動して版数を出す）──
    foreach ($exe in @('yt-dlp/yt-dlp.exe', 'ffmpeg/ffmpeg.exe', 'ffmpeg/ffprobe.exe', 'deno/deno.exe')) {
        $path = Join-Path $Destination $exe
        if (-not (Test-Path $path)) { throw "見つかりません: $path" }
    }
    if ($IsWindows) {
        & (Join-Path $Destination 'yt-dlp/yt-dlp.exe') --version
        & (Join-Path $Destination 'ffmpeg/ffmpeg.exe') -hide_banner -version | Select-Object -First 1
        & (Join-Path $Destination 'deno/deno.exe') --version | Select-Object -First 1
        if ($LASTEXITCODE -ne 0) { throw 'ツールを起動できませんでした' }
    }
}
finally {
    Remove-Item -Path $work -Recurse -Force -ErrorAction SilentlyContinue
}
