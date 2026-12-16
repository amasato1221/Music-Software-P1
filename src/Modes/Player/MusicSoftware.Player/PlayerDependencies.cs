using MusicSoftware.Audio.Separation;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.Settings;
using MusicSoftware.Player.Download;
using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation.Transcription;
using MusicSoftware.Player.Separation;
using MusicSoftware.Player.Services;

namespace MusicSoftware.Player;

/// <summary>
/// プレイヤーが使う部品。画面側（Views）が本物を、テストが偽物を渡す。
/// </summary>
public sealed class PlayerDependencies
{
    /// <summary>再生エンジン</summary>
    public required IPlaybackEngine Engine { get; init; }

    /// <summary>タグの読み取り</summary>
    public required ITagReader TagReader { get; init; }

    /// <summary>波形の作成</summary>
    public required IWaveformLoader WaveformLoader { get; init; }

    /// <summary>コードの解析</summary>
    public required IChordAnalyzer ChordAnalyzer { get; init; }

    /// <summary>プレイリストファイルの読み書き</summary>
    public ITextFileStore FileStore { get; init; } = new TextFileStore();

    /// <summary>
    /// 曲ごとの練習の記録（区間・キー・速度・再生位置）の保存先。画面側は設定とは別のファイル（player-songs.json）を渡す。
    /// null なら設定（settings.json）の "player.songs" 区画に保存する。
    /// </summary>
    public ISettingsStore? SongStore { get; init; }

    /// <summary>時刻（スリープタイマー用）</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>乱数（シャッフル用）</summary>
    public Random Random { get; init; } = new();

    /// <summary>ファイルがあるか</summary>
    public Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>フォルダの中のファイルを下の階層まで列挙する</summary>
    public Func<string, IEnumerable<string>> EnumerateFolder { get; init; } =
        folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories);

    /// <summary>裏のスレッドで処理を動かす（テストではその場で実行する）</summary>
    public Func<Action, Task> RunInBackground { get; init; } = Task.Run;

    /// <summary>YouTube 取り込みの部品（null なら取り込みは使えない）</summary>
    public YouTubeImportDependencies? YouTube { get; init; }

    /// <summary>パート分離の部品（null ならパート分離は使えない）</summary>
    public StemSeparationDependencies? StemSeparation { get; init; }

    /// <summary>
    /// 分離したパートをトラックに変える部品（変える方法の一覧と採譜の部品）。null ならトラックへの変換は使えない。
    /// パート分離の本体を共有部品（MusicSoftware.Audio.Separation）へ移したため、P1 だけが使うこの部品はここで渡す。
    /// </summary>
    public (StemTrackConverterRegistry Registry, TranscriptionServices Services)? StemTrackConversion { get; init; }
}
