# ライセンス一覧

Music Software P1（Windows 版・Mac 版）に同梱している、ほかの人が作った部品・音源・フォント・AI モデル・外部ツールの一覧です。
それぞれの作者に感謝します。ライセンスの全文は、各入手元か、アプリのフォルダにある LICENSE ファイルで読めます。

<!--
  書き方の決まり（Issue #177）:
  - 部品を足す・外す・入れ替えたときは、この一覧も同じ PR で直す（docs/リリース手順.md 7章）。
  - NuGet の部品は、パッケージ名をバッククォートで囲んで書く。src/ の csproj が参照している部品がここに無いと、
    テスト（Core.Tests の ThirdPartyNoticesRepositoryTests）が失敗する。
  - 同梱する音・フォント・モデルの置き場所は、リポジトリでのパスをバッククォートで囲み、フォルダなら最後に / を付けて書く。
    ここに無い場所の音・フォント・モデルのファイルがあると、同じテストが失敗する。
-->

## 画面・音・通信の部品（ライブラリ）

- NAudio 3.3（Mark Heath ほか）：MIT License。音の入出力・MIDI・VST3 プラグインの読み込み（Windows 版）。
  パッケージ `NAudio`、`NAudio.Core`、`NAudio.Midi`、`NAudio.Asio`、`NAudio.Vst3`（ほかに NAudio.Wasapi、NAudio.WinMM）。
  入手元 https://github.com/naudio/NAudio
- PortAudioSharp2 1.0.6（Fangjun Kuang）：Apache License 2.0。PortAudio 本体（Ross Bencina、Phil Burk ほか）：PortAudio License（MIT 形式）。音の入出力（Mac 版）。
  パッケージ `PortAudioSharp2`（ほかに org.k2fsa.portaudio.runtime.*）。入手元 https://github.com/csukuangfj/PortAudioSharp2 、http://www.portaudio.com
- MeltySynth 2.4.1（Nobuaki Tanaka）：MIT License。生楽器の音源（SoundFont）を鳴らす。
  パッケージ `MeltySynth`。入手元 https://github.com/sinshu/meltysynth
- TagLib#（TagLibSharp）2.3.0（Mono Project ほか）：GNU Lesser General Public License 2.1。曲の名前・アーティストなどの読み取りと、書き出したファイルへの書き込み。
  パッケージ `TagLibSharp`。アプリとは別の DLL（TagLibSharp.dll）として入っており、差し替えられます。ソースコード https://github.com/mono/taglib-sharp
- ONNX Runtime 1.32（Windows の GPU 版は 1.24、Intel Mac は 1.23）（Microsoft）：MIT License。パート分離・採譜の AI を動かす。
  パッケージ `Microsoft.ML.OnnxRuntime`、`Microsoft.ML.OnnxRuntime.DirectML`（ほかに Microsoft.ML.OnnxRuntime.Managed）。入手元 https://github.com/microsoft/onnxruntime
- DirectML 1.15（Microsoft）：Microsoft のソフトウェア ライセンス条項（Windows 向けアプリへの同梱・再配布が認められています）。パート分離の GPU 計算（Windows 版）。
  パッケージ `Microsoft.AI.DirectML`。入手元 https://github.com/microsoft/DirectML
- Velopack 1.2（Velopack Ltd ほか）：MIT License。インストールと自動更新。
  パッケージ `Velopack`。入手元 https://github.com/velopack/velopack
- Sentry SDK for .NET 7.1（Sentry）：MIT License。不具合の報告・意見の送信（送るのは同意したときだけ）。
  パッケージ `Sentry`。入手元 https://github.com/getsentry/sentry-dotnet
- QRCoder 1.9（Raffael Herrmann ほか）：MIT License。スマホからの取り込みの QR コード。
  パッケージ `QRCoder`。入手元 https://github.com/Shane32/QRCoder
- AvalonDock 4.72（Dirkster99 ほか）：Microsoft Public License（Ms-PL）。画面のパネルの配置（Windows 版）。
  パッケージ `Dirkster.AvalonDock`、`Dirkster.AvalonDock.Themes.VS2013`。入手元 https://github.com/Dirkster99/AvalonDock
- Avalonia 12.2（AvaloniaUI OÜ ほか）：MIT License。Mac 版の画面。
  パッケージ `Avalonia`、`Avalonia.Desktop`、`Avalonia.Themes.Fluent`、`Avalonia.Skia`（ほかに Avalonia.Native・Avalonia.Win32 などの Avalonia.*）。入手元 https://github.com/AvaloniaUI/Avalonia
- ANGLE（Avalonia.Angle.Windows.Natives、The ANGLE Project Authors）：BSD 3-Clause License。Avalonia の画面描画（Windows で動かすとき）。
- Dock 12.2（Wiesław Šoltés）：MIT License。Mac 版の画面のパネルの配置。
  パッケージ `Dock.Avalonia`、`Dock.Avalonia.Themes.Fluent`、`Dock.Model.Mvvm`（ほかに Dock.* の関連部品）。入手元 https://github.com/wieslawsoltes/Dock
- SkiaSharp 3.119・HarfBuzzSharp 8.3（Microsoft ほか）：MIT License。Skia（Google、BSD 3-Clause License）・HarfBuzz（Old MIT License）を含む。Mac 版の描画と文字の表示。
  入手元 https://github.com/mono/SkiaSharp
- CommunityToolkit.Mvvm 8.4（.NET Foundation）、MicroCom.Runtime、Tmds.DBus.Protocol：MIT License。Avalonia・Dock が使う部品。
- .NET 10（ランタイム・System.* の部品、.NET Foundation と Microsoft）：MIT License。アプリと一緒に入っています。入手元 https://github.com/dotnet/runtime
- Microsoft Visual C++ 再頒布可能パッケージの DLL（msvcp140.dll・vcruntime140.dll など、Microsoft）：Visual Studio のライセンス条項（アプリのフォルダへの同梱が認められています）。ONNX Runtime が使う（Windows 版）。

## 音源・音

- GeneralUser GS 2.0.3（S. Christian Collins）：GeneralUser GS License v2.0（ソフトへの組み込み・同梱が認められています）。生楽器の GM 音色。
  置き場所 `src/MusicSoftware.App/Assets/SoundFonts/`（ライセンス文 LICENSE.txt、出どころ CREDITS.md）。作者のサイト https://www.schristiancollins.com
- 内蔵ドラムの音「スタンダード」：Karoryfer Samples「Big Rusty Drums」「Swirly Drums」から切り出し。CC0 1.0（パブリックドメイン）。
  「エレクトロ」とクラップ：このアプリの作者が tools/drums/make_drums.py で合成した音（CC0 1.0 として扱います）。
  置き場所 `src/Modes/Sequencer/MusicSoftware.Sequencer/Assets/Drums/`（出どころ CREDITS.md）。入手元 https://github.com/sfzinstruments/karoryfer.big-rusty-drums 、https://github.com/sfzinstruments/karoryfer.swirly-drums
- 素材ブラウザの内蔵ループ（48個）：このアプリの作者が tools/loops/make_loops.py で作った音（ドラムは上の内蔵ドラムの音を並べたもの、ほかは合成）。CC0 1.0 として扱います。
  置き場所 `src/MusicSoftware.App/Assets/Loops/`（出どころ CREDITS.md）

## フォント

- Bravura（Steinberg Media Technologies GmbH）：SIL Open Font License 1.1。楽譜・TAB 譜の記号。
  置き場所 `src/Modes/Sequencer/MusicSoftware.Sequencer.Views/Fonts/`（ライセンス文はアプリのフォルダの licenses\Bravura-OFL.txt）。入手元 https://github.com/steinbergmedia/bravura

## AI モデル

- Basic Pitch 0.4.0（`nmp.onnx`、Spotify AB）：Apache License 2.0。音を音符に変える採譜。
  置き場所 `src/Modes/Player/MusicSoftware.Player/Models/BasicPitch/`（LICENSE.txt・NOTICE.txt を一緒に配っています）。入手元 https://github.com/spotify/basic-pitch
- HTDemucs（Meta）の ONNX 版（StemSplitio/htdemucs-onnx、htdemucs-6s-onnx）：MIT License。パート分離。
  アプリには同梱せず、初めてパート分離を使うときに利用者の同意を得てインターネットから取得します。
  モデルの重みは研究目的のデータで学習されており、作者は商用利用の許諾を示していません。個人で楽しむ範囲で使ってください。
  入手元 https://huggingface.co/StemSplitio/htdemucs-onnx 、https://github.com/facebookresearch/demucs

## 外部ツール（URL から取り込み）

アプリとは結合せず、別のプログラムとして起動して使います。ライセンス文はアプリのフォルダの tools にある LICENSE ファイルと THIRD-PARTY-NOTICES.txt にあります。

- yt-dlp：The Unlicense（パブリックドメイン）。入手元 https://github.com/yt-dlp/yt-dlp
- FFmpeg（LGPL 版のビルド。GPL のみの部品は含みません）：GNU Lesser General Public License 2.1 以降。
  ソースコード https://ffmpeg.org/download.html 。Windows 版のビルドは https://github.com/BtbN/FFmpeg-Builds 、Mac 版はこのアプリのリポジトリの build/build-ffmpeg-mac.sh で公式ソースから作っています。
- Deno（Deno Land Inc.）：MIT License。入手元 https://github.com/denoland/deno
