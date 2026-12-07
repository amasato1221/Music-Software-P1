namespace MusicSoftware.Synth.Engine;

/// <summary>プリセット（名前付きの音色）の取り出し元。</summary>
public interface IPresetSource
{
    /// <summary>プリセット名の一覧（初期プリセット → 利用者のプリセットの順）</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>名前から音色を探す（複製を返す）。見つからない・読めない場合は null。</summary>
    SynthPatch? Find(string name);
}
