# 内蔵ドラムの音について

シーケンサーの内蔵ドラム（`standard`・`electro`）の音の出どころとライセンスです。

## standard（スタンダード）

次の CC0-1.0（パブリックドメイン）の素材から、強さ1段階・1音ずつを切り出し、48kHz・モノラル・16bit に変換して長さと音量をそろえたものです。

| ファイル | 元の素材 |
| --- | --- |
| kick.wav | Karoryfer Samples「Big Rusty Drums」kick_24（kick と oh のマイクを混ぜたもの） |
| snare.wav | 同 snare_14/center（top と oh を混ぜたもの） |
| sidestick.wav | 同 snare_14/sidestick |
| hihat_closed.wav / hihat_pedal.wav / hihat_open.wav | 同 hihat_14（tc / chik / open） |
| tom_low.wav / tom_mid.wav / tom_high.wav | 同 tom_18 / tom_15 / tom_14（center） |
| crash.wav | 同 crash_17 |
| ride.wav | 同 ride_22 |
| cowbell.wav | Karoryfer Samples「Swirly Drums」cowbell |
| clap.wav | 自作（tools/drums/make_drums.py で合成） |

- Big Rusty Drums: https://github.com/sfzinstruments/karoryfer.big-rusty-drums （CC0-1.0）
- Swirly Drums: https://github.com/sfzinstruments/karoryfer.swirly-drums （CC0-1.0）

CC0 のため表示の義務はありませんが、感謝を込めて記載しています。

## electro（エレクトロ）

すべて `tools/drums/make_drums.py` で合成した自作の音です。CC0-1.0 として扱います。

## 作り直し方

```
python3 tools/drums/make_drums.py <big-rusty-drums のフォルダ> <swirly-drums のフォルダ> <出力フォルダ>
```

（ffmpeg と numpy が必要です）
