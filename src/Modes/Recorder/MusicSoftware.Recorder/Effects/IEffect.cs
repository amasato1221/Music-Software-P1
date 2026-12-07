using NAudio.Wave;

namespace MusicSoftware.Recorder.Effects;

/// <summary>
/// エフェクト1つ。詳細設計書 7.1 の形に、チェーンから直接呼ぶための
/// TypeId / TailSeconds / Prepare / Process を加えたもの。
/// </summary>
public interface IEffect
{
    /// <summary>種類のID（"reverb" など。プリセットの保存に使う）</summary>
    string TypeId { get; }

    /// <summary>表示名（例「リバーブ」）</summary>
    string Name { get; }

    /// <summary>有効かどうか。false のときは音を素通しする。</summary>
    bool Enabled { get; set; }

    /// <summary>パラメーター一覧</summary>
    IReadOnlyList<EffectParameter> Parameters { get; }

    /// <summary>入力が終わったあとも音が残る長さ（秒）。ファイルにかけるとき末尾に足す。</summary>
    double TailSeconds { get; }

    /// <summary>音を包んでエフェクトをかける（単体で使うとき）。</summary>
    ISampleProvider Attach(ISampleProvider input);

    /// <summary>サンプリング周波数とチャンネル数に合わせて内部のバッファを用意する。同じ値なら何もしない。</summary>
    void Prepare(int sampleRate, int channels);

    /// <summary>インターリーブされたサンプル列にその場でエフェクトをかける（音声スレッドから呼ばれる）。</summary>
    void Process(Span<float> samples);

    /// <summary>残響などの内部状態を消す。</summary>
    void Reset();
}

/// <summary>エフェクトのパラメーター1つ。</summary>
public sealed class EffectParameter
{
    private float _value;

    /// <summary>保存用のキー（例 "mix"）</summary>
    public required string Key { get; init; }

    /// <summary>表示名（例「残響時間」）</summary>
    public required string Name { get; init; }

    /// <summary>最小値</summary>
    public required float Min { get; init; }

    /// <summary>最大値</summary>
    public required float Max { get; init; }

    /// <summary>初期値</summary>
    public required float Default { get; init; }

    /// <summary>単位（"ms", "dB", "%" など）</summary>
    public string Unit { get; init; } = "";

    /// <summary>現在の値。範囲外の値は最小値～最大値に収める。</summary>
    public float Value
    {
        get => _value;
        set => _value = float.IsNaN(value) ? Default : Math.Clamp(value, Min, Max);
    }
}
