using MusicSoftware.Player.Playback;
using MusicSoftware.Player.Separation.Transcription;

namespace MusicSoftware.Player.Separation;

/// <summary>
/// パート分離が使う部品。画面側（Views）が本物を、テストが偽物を渡す。
/// </summary>
public sealed class StemSeparationDependencies
{
    /// <summary>音楽ファイルを開くデコーダー（開けなければ例外）。分離元の曲と、分離した WAV の再生に使う。</summary>
    public required Func<string, IAudioDecoder> OpenDecoder { get; init; }

    /// <summary>モデルを置くフォルダ（%LOCALAPPDATA%\MusicSoftwareP1\models）</summary>
    public required string ModelFolder { get; init; }

    /// <summary>保存先の既定（ミュージック\MusicSoftwareP1\パート分離）</summary>
    public required string DefaultSaveFolder { get; init; }

    /// <summary>モデルを開く（パス・期待するパート数・計算のしかた。壊れている・形が違うときは InvalidDataException）</summary>
    public Func<string, int, OnnxComputeOptions, IStemModel> OpenModel { get; init; } = OnnxStemModel.Open;

    /// <summary>モデルの取得に使う HttpClient を作る（使い終わったら Dispose する）</summary>
    public Func<HttpClient> CreateHttpClient { get; init; } = () => new HttpClient { Timeout = TimeSpan.FromMinutes(30) };

    /// <summary>ファイルがあるか</summary>
    public Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>フォルダがあるか</summary>
    public Func<string, bool> DirectoryExists { get; init; } = Directory.Exists;

    /// <summary>フォルダを作る</summary>
    public Action<string> CreateDirectory { get; init; } = path => Directory.CreateDirectory(path);

    /// <summary>書き込み用に開く（上書き）</summary>
    public Func<string, Stream> OpenWrite { get; init; } = path => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);

    /// <summary>ファイルを消す（無ければ何もしない）</summary>
    public Action<string> DeleteFile { get; init; } = File.Delete;

    /// <summary>空のフォルダを消す</summary>
    public Action<string> DeleteEmptyDirectory { get; init; } = path => Directory.Delete(path, recursive: false);

    /// <summary>ファイルを移す（上書き）</summary>
    public Action<string, string> MoveFile { get; init; } = (source, destination) => File.Move(source, destination, overwrite: true);

    /// <summary>エクスプローラーで開く</summary>
    public Action<string> OpenInExplorer { get; init; } = _ => { };

    /// <summary>裏のスレッドで処理を動かす（テストではその場で実行する）</summary>
    public Func<Action, Task> RunInBackground { get; init; } = Task.Run;

    /// <summary>
    /// AI を動かす前の確認。問題があればその説明を、なければ null を返す（Windows では Visual C++ ランタイムの版を確かめる。VcRuntimeCheck）。
    /// </summary>
    public Func<string?> CheckRuntime { get; init; } = () => null;

    /// <summary>
    /// 分離したパートをトラックに変える部品（変える方法の一覧と採譜の部品）。null ならトラックへの変換は使えない。
    /// </summary>
    public (StemTrackConverterRegistry Registry, TranscriptionServices Services)? TrackConversion { get; init; }

    /// <summary>時刻（経過時間・残り時間の表示用）</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>モデルのファイルの場所（4パート版）</summary>
    public string ModelPath => ModelPathFor(StemModelInfo.Four);

    /// <summary>モデルのファイルの場所</summary>
    /// <param name="spec">使うモデル</param>
    public string ModelPathFor(StemModelSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Path.Combine(ModelFolder, spec.FileName);
    }
}
