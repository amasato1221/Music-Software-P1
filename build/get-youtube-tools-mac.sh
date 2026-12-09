#!/usr/bin/env bash
# Mac 版の YouTube 取り込みで使うツール（yt-dlp・Deno・FFmpeg）を発行フォルダの tools/ に置く。
# Windows 用の build/Get-YouTubeTools.ps1 の Mac 版。リリースのワークフロー（.github/workflows/release.yml）から呼ぶ。
#
#   tools/yt-dlp/yt-dlp   … yt-dlp 最新版の yt-dlp_macos（Intel・Apple シリコン両用、Unlicense）  https://github.com/yt-dlp/yt-dlp
#   tools/deno/deno       … Deno 最新版（CPU ごと、MIT）                                            https://github.com/denoland/deno
#   tools/ffmpeg/ffmpeg, ffprobe … build/build-ffmpeg-mac.sh で公式ソースから作った LGPL 版
#
# yt-dlp と Deno は公式の配布元から取得し、公式のチェックサム（SHA-256）と一致しなければ止める。
#
# 使い方: build/get-youtube-tools-mac.sh --destination publish/tools --arch x86_64 --ffmpeg out/ffmpeg
#   --arch    x86_64（Intel Mac）か arm64（Apple シリコン）。Deno の種類を選ぶ
#   --ffmpeg  build/build-ffmpeg-mac.sh の --output に指定したフォルダ
set -euo pipefail

destination=''
arch=''
ffmpeg_dir=''

fail() { echo "エラー: $*" >&2; exit 1; }

while [[ $# -gt 0 ]]; do
  case "$1" in
    --destination) destination="${2:-}"; shift 2 ;;
    --arch)        arch="${2:-}"; shift 2 ;;
    --ffmpeg)      ffmpeg_dir="${2:-}"; shift 2 ;;
    *) fail "知らない引数です: $1" ;;
  esac
done

[[ -n "$destination" ]] || fail "--destination を指定してください"
case "$arch" in
  x86_64) deno_target='x86_64-apple-darwin' ;;
  arm64)  deno_target='aarch64-apple-darwin' ;;
  *) fail "--arch は x86_64 か arm64 を指定してください（指定: '${arch}'）" ;;
esac
for f in ffmpeg ffprobe LICENSE.txt; do
  [[ -f "${ffmpeg_dir}/${f}" ]] || fail "FFmpeg が見つかりません: ${ffmpeg_dir}/${f}（先に build/build-ffmpeg-mac.sh を実行してください）"
done

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# SHA-256 を計算する（Mac は shasum、Linux は sha256sum）
sha256_of() {
  if command -v shasum >/dev/null 2>&1; then shasum -a 256 "$1" | awk '{print $1}'
  else sha256sum "$1" | awk '{print $1}'; fi
}

# チェックサムの一覧（「ハッシュ  ファイル名」の行）から、そのファイルのハッシュを取り出す
listed_hash() {
  local list="$1" name="$2" hash
  hash="$(awk -v n="$name" '{ f=$NF; sub(/^\*/, "", f); if (f == n) { print $1; exit } }' "$list")"
  [[ -n "$hash" ]] || fail "チェックサムが見つかりません: $name"
  echo "$hash"
}

# ダウンロードしてハッシュを確かめる。違えば止める
save_verified() {
  local url="$1" out="$2" expected="$3" actual
  curl -fsSL --retry 3 -o "$out" "$url"
  actual="$(sha256_of "$out")"
  [[ "$(tr 'A-F' 'a-f' <<<"$expected")" == "$actual" ]] || fail "ハッシュが一致しません: $url"
  echo "取得: $url"
}

mkdir -p "$destination"

# ── yt-dlp（Mac 用は1つのファイルで Intel・Apple シリコンの両方に対応）──
yt_dir="$destination/yt-dlp"
mkdir -p "$yt_dir"
yt_base='https://github.com/yt-dlp/yt-dlp/releases/latest/download'
curl -fsSL --retry 3 -o "$work/SHA2-256SUMS" "$yt_base/SHA2-256SUMS"
# 置き換えの中で止めても全体は止まらないため、先に変数へ入れる（見つからなければここで止まる）
yt_hash="$(listed_hash "$work/SHA2-256SUMS" 'yt-dlp_macos')"
save_verified "$yt_base/yt-dlp_macos" "$yt_dir/yt-dlp" "$yt_hash"
chmod 755 "$yt_dir/yt-dlp"
curl -fsSL --retry 3 -o "$yt_dir/LICENSE.txt" 'https://raw.githubusercontent.com/yt-dlp/yt-dlp/master/LICENSE'

# ── Deno（CPU ごと）──
dn_base='https://github.com/denoland/deno/releases/latest/download'
dn_zip="deno-${deno_target}.zip"
curl -fsSL --retry 3 -o "$work/deno.sha256sum" "$dn_base/${dn_zip}.sha256sum"
dn_sum="$(grep -oE '[0-9A-Fa-f]{64}' "$work/deno.sha256sum" | head -n 1 || true)"
[[ -n "$dn_sum" ]] || fail 'Deno のチェックサムが読めません'
save_verified "$dn_base/$dn_zip" "$work/deno.zip" "$dn_sum"
dn_dir="$destination/deno"
mkdir -p "$dn_dir"
unzip -q -o "$work/deno.zip" -d "$dn_dir"
chmod 755 "$dn_dir/deno"
curl -fsSL --retry 3 -o "$dn_dir/LICENSE.md" 'https://raw.githubusercontent.com/denoland/deno/main/LICENSE.md'

# ── FFmpeg（LGPL 版、公式ソースから作ったもの）──
ff_dir="$destination/ffmpeg"
mkdir -p "$ff_dir"
cp "$ffmpeg_dir/ffmpeg" "$ffmpeg_dir/ffprobe" "$ffmpeg_dir/LICENSE.txt" "$ff_dir/"
chmod 755 "$ff_dir/ffmpeg" "$ff_dir/ffprobe"

# ── 第三者ソフトウェアの表示 ──
cp "$script_dir/THIRD-PARTY-NOTICES-tools.txt" "$destination/THIRD-PARTY-NOTICES.txt"

# ── 置けたか確かめる（Mac では実際に起動して版数を出す）──
for exe in yt-dlp/yt-dlp ffmpeg/ffmpeg ffmpeg/ffprobe deno/deno; do
  [[ -x "$destination/$exe" ]] || fail "見つからないか実行できません: $destination/$exe"
done
if [[ "$(uname -s)" == "Darwin" ]]; then
  "$destination/yt-dlp/yt-dlp" --version
  "$destination/ffmpeg/ffmpeg" -hide_banner -version | head -n 1
  "$destination/deno/deno" --version | head -n 1
fi
