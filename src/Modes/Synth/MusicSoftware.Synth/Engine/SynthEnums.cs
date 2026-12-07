namespace MusicSoftware.Synth.Engine;

/// <summary>オシレーターの波形</summary>
public enum OscWaveform
{
    /// <summary>サイン波</summary>
    Sine,

    /// <summary>矩形波</summary>
    Square,

    /// <summary>ノコギリ波</summary>
    Saw,

    /// <summary>三角波</summary>
    Triangle,

    /// <summary>ノイズ（ホワイトノイズ）</summary>
    Noise,
}

/// <summary>フィルターの種類</summary>
public enum FilterMode
{
    /// <summary>ローパス（高い音を削る）</summary>
    LowPass,

    /// <summary>ハイパス（低い音を削る）</summary>
    HighPass,

    /// <summary>バンドパス（カットオフ付近だけ通す）</summary>
    BandPass,
}

/// <summary>LFO の波形</summary>
public enum LfoWaveform
{
    /// <summary>サイン波</summary>
    Sine,

    /// <summary>三角波</summary>
    Triangle,

    /// <summary>矩形波</summary>
    Square,

    /// <summary>ノコギリ波</summary>
    Saw,

    /// <summary>ランダム（周期ごとに値が変わる）</summary>
    Random,
}

/// <summary>LFO の適用先</summary>
public enum LfoTarget
{
    /// <summary>音程（ビブラート）</summary>
    Pitch,

    /// <summary>フィルターのカットオフ（ワウ）</summary>
    Filter,

    /// <summary>音量（トレモロ）</summary>
    Volume,
}

/// <summary>発音の方式</summary>
public enum VoiceMode
{
    /// <summary>ポリ（和音を鳴らせる。最大16音）</summary>
    Poly,

    /// <summary>モノ（1音だけ。新しい音ごとにエンベロープを最初から）</summary>
    Mono,

    /// <summary>レガート（1音だけ。前の鍵盤を押したまま弾くとエンベロープを続ける）</summary>
    Legato,
}

/// <summary>アルペジエーターの並び順</summary>
public enum ArpMode
{
    /// <summary>上昇</summary>
    Up,

    /// <summary>下降</summary>
    Down,

    /// <summary>往復</summary>
    UpDown,

    /// <summary>ランダム</summary>
    Random,
}

/// <summary>エンベロープの段階</summary>
public enum EnvelopeStage
{
    /// <summary>停止中</summary>
    Idle,

    /// <summary>立ち上がり</summary>
    Attack,

    /// <summary>減衰</summary>
    Decay,

    /// <summary>持続</summary>
    Sustain,

    /// <summary>余韻（鍵盤を離した後）</summary>
    Release,
}
