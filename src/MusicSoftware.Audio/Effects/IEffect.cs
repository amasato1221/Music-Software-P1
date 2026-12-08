using NAudio.Wave;

namespace MusicSoftware.Audio.Effects;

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

    /// <summary>
    /// 選択肢の名前（モード切り替え用。例「テープ」「真空管」）。null なら連続値。
    /// 選択肢があるときは Min=0、Max=選択肢の数-1 とし、値は四捨五入した添字になる。
    /// </summary>
    public IReadOnlyList<string>? Labels { get; init; }

    /// <summary>現在の値。範囲外の値は最小値～最大値に収める。選択肢があるときは整数に丸める。</summary>
    public float Value
    {
        get => _value;
        set
        {
            float v = float.IsNaN(value) ? Default : Math.Clamp(value, Min, Max);
            _value = Labels is null ? v : MathF.Round(v, MidpointRounding.AwayFromZero);
        }
    }

    /// <summary>選択肢の添字（選択肢がないときは四捨五入した値）。</summary>
    public int Index => (int)MathF.Round(_value, MidpointRounding.AwayFromZero);

    /// <summary>選択中の名前（選択肢がないときは null）。</summary>
    public string? Label => Labels is { Count: > 0 } labels ? labels[Math.Clamp(Index, 0, labels.Count - 1)] : null;
}
