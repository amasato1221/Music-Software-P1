namespace MusicSoftware.Sequencer.Drums;

/// <summary>内蔵ドラムの音1つ（ステップ入力の行として追加できる単位）。</summary>
/// <param name="Note">鳴らすノート番号（GM ドラムの並び）</param>
/// <param name="Name">表示名</param>
/// <param name="FileName">キットのフォルダ内の WAV ファイル名</param>
public sealed record DrumSoundInfo(int Note, string Name, string FileName);

/// <summary>
/// GM（General MIDI）のドラムの並びと、内蔵キットの音の対応。
/// MIDI ファイルのドラム（チャンネル10）もこの表で近い音に割り当てて鳴らす。
/// </summary>
public static class DrumMap
{
    /// <summary>ステップ入力の「＋」から選べる音（並び順のまま表示する）</summary>
    public static IReadOnlyList<DrumSoundInfo> Sounds { get; } = new DrumSoundInfo[]
    {
        new(36, "キック", "kick.wav"),
        new(38, "スネア", "snare.wav"),
        new(37, "サイドスティック", "sidestick.wav"),
        new(39, "クラップ", "clap.wav"),
        new(42, "ハイハット（閉）", "hihat_closed.wav"),
        new(44, "ハイハット（ペダル）", "hihat_pedal.wav"),
        new(46, "ハイハット（開）", "hihat_open.wav"),
        new(41, "タム（低）", "tom_low.wav"),
        new(45, "タム（中）", "tom_mid.wav"),
        new(48, "タム（高）", "tom_high.wav"),
        new(49, "クラッシュ", "crash.wav"),
        new(51, "ライド", "ride.wav"),
        new(56, "カウベル", "cowbell.wav"),
    };

    /// <summary>内蔵キットにない GM の音を、近い音へ置き換える表</summary>
    private static readonly Dictionary<int, int> Aliases = new()
    {
        [35] = 36, // アコースティック・バスドラム
        [40] = 38, // エレクトリック・スネア
        [43] = 41, // ハイ・フロアタム
        [47] = 45, // ロー・ミッドタム
        [50] = 48, // ハイタム
        [52] = 49, // チャイナ
        [55] = 49, // スプラッシュ
        [57] = 49, // クラッシュ2
        [53] = 51, // ライドベル
        [59] = 51, // ライド2
    };

    /// <summary>ハイハットを閉じる音（鳴ると開いたハイハットを止める）</summary>
    public static IReadOnlyList<int> HiHatClosingNotes { get; } = new[] { 42, 44 };

    /// <summary>開いたハイハットのノート番号</summary>
    public const int OpenHiHatNote = 46;

    /// <summary>ノート番号に対応する内蔵の音（別名も解決する）。なければ null。</summary>
    public static DrumSoundInfo? Find(int note)
    {
        int resolved = Aliases.TryGetValue(note, out int alias) ? alias : note;
        return Sounds.FirstOrDefault(s => s.Note == resolved);
    }

    /// <summary>ノート番号の表示名（内蔵の音でなければ「ノート 番号」）。</summary>
    public static string NameOf(int note) => Find(note)?.Name ?? $"ノート {note}";
}
