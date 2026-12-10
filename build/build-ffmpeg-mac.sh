#!/usr/bin/env bash
# Mac 版の YouTube 取り込みで使う FFmpeg（LGPL 版）を、ffmpeg.org の公式ソースから組み立てる。
# リリースのワークフロー（.github/workflows/release.yml）の Mac のジョブから呼ぶ。
#
# Mac 用の LGPL 版の配布元が見つからないため、公式ソースから自前で作る（2026-12-09 本人決定、設計書 05 の U-03）。
# - GPL・nonfree の部品は入れない（--enable-gpl / --enable-nonfree を付けない）。
# - 外部ライブラリの自動検出を止める（--disable-autodetect）。ランナーに Homebrew の x264 などがあっても
#   GPL の部品が紛れ込まないようにするため。
# - 使うのは ffmpeg と ffprobe だけ（ffplay・ネットワーク機能・文書は作らない）。静的リンクで1ファイルにする。
# - 取得したソースは FFmpeg のリリース署名鍵（指紋を固定）で署名を確かめる。違えば止める。
#
# 使い方:
#   build/build-ffmpeg-mac.sh --version 9.1 --arch x86_64 --output out/ffmpeg [--source ffmpeg-9.1.tar.xz]
#     --version  FFmpeg のリリース番号（ffmpeg.org/releases/ffmpeg-<番号>.tar.xz）
#     --arch     作る CPU の種類（x86_64＝Intel Mac、arm64＝Apple シリコン）。ランナーと違えばクロスコンパイル
#     --output   ffmpeg・ffprobe・LICENSE を置くフォルダ
#     --source   取得済みのソースを使う（署名の確認は省く。手元での試験用）
#     --dry-run  configure に渡す引数を表示して終わる（試験用）
set -euo pipefail

# FFmpeg のリリース署名鍵の指紋（https://ffmpeg.org/download.html#releases、鍵は https://ffmpeg.org/ffmpeg-devel.asc）
readonly FFMPEG_KEY_FINGERPRINT='FCF986EA15E6E293A5644F10B4322F04D67658D8'
# 対応する最も古い macOS（.NET 10 が対応する macOS 14 に合わせる）
readonly MACOS_MIN='14.0'

version=''
arch=''
output=''
source_tarball=''
dry_run=0

fail() { echo "エラー: $*" >&2; exit 1; }

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) version="${2:-}"; shift 2 ;;
    --arch)    arch="${2:-}"; shift 2 ;;
    --output)  output="${2:-}"; shift 2 ;;
    --source)  source_tarball="${2:-}"; shift 2 ;;
    --dry-run) dry_run=1; shift ;;
    *) fail "知らない引数です: $1" ;;
  esac
done

[[ "$version" =~ ^[0-9]+(\.[0-9]+){1,2}$ ]] || fail "--version は 9.1 や 9.1.1 の形で指定してください（指定: '${version}'）"
[[ "$arch" == "x86_64" || "$arch" == "arm64" ]] || fail "--arch は x86_64 か arm64 を指定してください（指定: '${arch}'）"
[[ -n "$output" ]] || fail "--output を指定してください"

# configure に渡す引数（LGPL・静的・ffmpeg と ffprobe だけ）
configure_args=(
  --disable-autodetect
  --disable-gpl
  --disable-nonfree
  --disable-shared --enable-static
  --disable-ffplay --enable-ffmpeg --enable-ffprobe
  --disable-network
  --disable-doc
  --disable-debug
  --arch="$arch"
  --extra-cflags="-arch $arch -mmacosx-version-min=$MACOS_MIN"
  --extra-ldflags="-arch $arch -mmacosx-version-min=$MACOS_MIN"
)

# ランナーの CPU と違うときはクロスコンパイル（Intel のランナーがなくなっても Apple シリコンで Intel 用を作れるように）
host_arch="$(uname -m)"
if [[ "$host_arch" != "$arch" ]]; then
  configure_args+=(--enable-cross-compile --target-os=darwin)
fi

# Intel 用の高速化（アセンブリ）には nasm が要る。無ければ使わない（音声の変換だけなので速度は十分）
if [[ "$arch" == "x86_64" ]] && ! command -v nasm >/dev/null 2>&1; then
  configure_args+=(--disable-x86asm)
fi

if [[ $dry_run -eq 1 ]]; then
  printf '%s\n' "${configure_args[@]}"
  exit 0
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

if [[ -n "$source_tarball" ]]; then
  [[ -f "$source_tarball" ]] || fail "ソースが見つかりません: $source_tarball"
  cp "$source_tarball" "$work/ffmpeg.tar.xz"
else
  base="https://ffmpeg.org/releases/ffmpeg-${version}.tar.xz"
  curl -fsSL --retry 3 -o "$work/ffmpeg.tar.xz" "$base"
  curl -fsSL --retry 3 -o "$work/ffmpeg.tar.xz.asc" "${base}.asc"
  curl -fsSL --retry 3 -o "$work/ffmpeg-devel.asc" "https://ffmpeg.org/ffmpeg-devel.asc"

  # 署名を確かめる。鍵は指紋で固定し、別の鍵で署名されていたら止める
  export GNUPGHOME="$work/gnupg"
  mkdir -p "$GNUPGHOME"; chmod 700 "$GNUPGHOME"
  gpg --batch --quiet --import "$work/ffmpeg-devel.asc"
  status="$(gpg --batch --status-fd 1 --verify "$work/ffmpeg.tar.xz.asc" "$work/ffmpeg.tar.xz" 2>/dev/null || true)"
  grep -q "^\[GNUPG:\] VALIDSIG ${FFMPEG_KEY_FINGERPRINT} " <<<"$status" \
    || grep -q "^\[GNUPG:\] VALIDSIG .* ${FFMPEG_KEY_FINGERPRINT}\$" <<<"$status" \
    || fail "FFmpeg のソースの署名を確かめられませんでした（${base}）"
  echo "署名を確認しました: ffmpeg-${version}.tar.xz"
fi

tar -xJf "$work/ffmpeg.tar.xz" -C "$work"
src="$(find "$work" -maxdepth 1 -type d -name 'ffmpeg-*' | head -n 1)"
[[ -n "$src" ]] || fail "ソースを展開できませんでした"

(
  cd "$src"
  ./configure --prefix="$work/install" "${configure_args[@]}"
  make -j"$(sysctl -n hw.ncpu 2>/dev/null || nproc)"
  make install
)

# GPL・nonfree が入っていないことを確かめる（configure の結果の license 行）
license_line="$(grep -E '^#define FFMPEG_LICENSE ' "$src/config.h" || true)"
grep -q 'LGPL' <<<"$license_line" || fail "LGPL 版になっていません: ${license_line}"

mkdir -p "$output"
cp "$work/install/bin/ffmpeg" "$work/install/bin/ffprobe" "$output/"
cp "$src/COPYING.LGPLv2.1" "$output/LICENSE.txt"
chmod 755 "$output/ffmpeg" "$output/ffprobe"
echo "作成しました: ${output}（${license_line}、${arch}、macOS ${MACOS_MIN} 以降）"
