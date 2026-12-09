using System.Globalization;

namespace MusicSoftware.Audio.SoundFonts;

/// <summary>
/// 一般的な MIDI 規格（GM）の音色。音色名と音色番号を相互に変換する。
/// 音色名は「GM: アコースティックピアノ」（楽器、0～127）と「GMドラム: スタンダード」（ドラムキット、0～127）。
/// 音源ファイルが無くても使える（.mid 書き出しで音色番号を書くときなど）。
/// </summary>
public static class GmPresets
{
    /// <summary>楽器の音色名の頭</summary>
    public const string MelodicPrefix = "GM: ";

    /// <summary>ドラムキットの音色名の頭</summary>
    public const string DrumKitPrefix = "GMドラム: ";

    /// <summary>名前の決まっていないドラムキットの名前の頭（「キット5」）</summary>
    public const string UnnamedKitPrefix = "キット";

    /// <summary>既定の音色（アコースティックピアノ）</summary>
    public static string DefaultPreset => MelodicName(0);

    private static readonly string[] MelodicNames =
    {
        // ピアノ
        "アコースティックピアノ", "ブライトピアノ", "エレクトリック・グランドピアノ", "ホンキートンク",
        "エレピ1", "エレピ2", "ハープシコード", "クラビネット",

        // 鍵盤打楽器
        "チェレスタ", "グロッケンシュピール", "オルゴール", "ビブラフォン",
        "マリンバ", "シロフォン", "チューブラーベル", "ダルシマー",

        // オルガン
        "ドローバーオルガン", "パーカッシブオルガン", "ロックオルガン", "チャーチオルガン",
        "リードオルガン", "アコーディオン", "ハーモニカ", "バンドネオン",

        // ギター
        "ナイロンギター", "スチールギター", "ジャズギター", "クリーンギター",
        "ミュートギター", "オーバードライブギター", "ディストーションギター", "ギターハーモニクス",

        // ベース
        "アコースティックベース", "エレキベース(指)", "エレキベース(ピック)", "フレットレスベース",
        "スラップベース1", "スラップベース2", "シンセベース1", "シンセベース2",

        // 弦楽器
        "バイオリン", "ビオラ", "チェロ", "コントラバス",
        "トレモロ弦", "ピチカート弦", "ハープ", "ティンパニ",

        // 合奏
        "弦楽合奏1", "弦楽合奏2", "シンセストリングス1", "シンセストリングス2",
        "コーラス(アー)", "ボイス(ウー)", "シンセボイス", "オーケストラヒット",

        // 金管
        "トランペット", "トロンボーン", "チューバ", "ミュートトランペット",
        "ホルン", "ブラスセクション", "シンセブラス1", "シンセブラス2",

        // リード楽器
        "ソプラノサックス", "アルトサックス", "テナーサックス", "バリトンサックス",
        "オーボエ", "イングリッシュホルン", "ファゴット", "クラリネット",

        // 笛
        "ピッコロ", "フルート", "リコーダー", "パンフルート",
        "ボトルブロウ", "尺八", "口笛", "オカリナ",

        // シンセリード
        "リード(矩形波)", "リード(ノコギリ波)", "リード(カリオペ)", "リード(チフ)",
        "リード(チャラン)", "リード(ボイス)", "リード(5度)", "リード(ベース+リード)",

        // シンセパッド
        "パッド(ニューエイジ)", "パッド(ウォーム)", "パッド(ポリシンセ)", "パッド(クワイア)",
        "パッド(ボウ)", "パッド(メタリック)", "パッド(ハロー)", "パッド(スイープ)",

        // シンセ効果
        "効果(雨)", "効果(サウンドトラック)", "効果(クリスタル)", "効果(アトモスフィア)",
        "効果(ブライトネス)", "効果(ゴブリン)", "効果(エコー)", "効果(SF)",

        // 民族楽器
        "シタール", "バンジョー", "三味線", "琴",
        "カリンバ", "バグパイプ", "フィドル", "シャナイ",

        // 打楽器
        "ティンクルベル", "アゴゴ", "スチールドラム", "ウッドブロック",
        "太鼓", "メロディックタム", "シンセドラム", "リバースシンバル",

        // 効果音
        "ギターフレットノイズ", "ブレスノイズ", "海岸", "鳥のさえずり",
        "電話のベル", "ヘリコプター", "拍手", "銃声",
    };

    private static readonly Dictionary<int, string> KitNames = new()
    {
        [0] = "スタンダード",
        [1] = "スタンダード2",
        [2] = "スタンダード3",
        [8] = "ルーム",
        [16] = "パワー",
        [24] = "エレクトロニック",
        [25] = "TR-808/909",
        [26] = "ダンス",
        [32] = "ジャズ",
        [40] = "ブラシ",
        [48] = "オーケストラ",
        [56] = "効果音",
        [127] = "CM-64/32L",
    };

    private static readonly Dictionary<string, int> MelodicByName =
        MelodicNames.Select((name, index) => (name, index)).ToDictionary(x => x.name, x => x.index, StringComparer.Ordinal);

    private static readonly Dictionary<string, int> KitByName =
        KitNames.ToDictionary(x => x.Value, x => x.Key, StringComparer.Ordinal);

    /// <summary>楽器の音色名（「GM: アコースティックピアノ」）。</summary>
    /// <param name="program">音色番号（0～127）</param>
    /// <exception cref="ArgumentOutOfRangeException">番号が範囲外</exception>
    public static string MelodicName(int program)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(program);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(program, 127);
        return MelodicPrefix + MelodicNames[program];
    }

    /// <summary>ドラムキットの音色名（「GMドラム: スタンダード」。名前の決まっていない番号は「GMドラム: キット5」）。</summary>
    /// <param name="kit">キット番号（0～127）</param>
    /// <exception cref="ArgumentOutOfRangeException">番号が範囲外</exception>
    public static string DrumKitName(int kit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(kit, 127);
        return DrumKitPrefix + (KitNames.TryGetValue(kit, out string? name) ? name : UnnamedKitPrefix + kit.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>GM の音色名か（楽器・ドラムキットのどちらか）。</summary>
    public static bool IsGmPreset(string? presetName) => TryParse(presetName, out _);

    /// <summary>GM のドラムキットの音色名か。</summary>
    public static bool IsDrumKit(string? presetName) => TryParse(presetName, out GmPreset preset) && preset.IsDrumKit;

    /// <summary>音色名を音色番号に変換する。</summary>
    /// <returns>GM の音色名なら true</returns>
    public static bool TryParse(string? presetName, out GmPreset preset)
    {
        preset = default;
        if (presetName is null)
        {
            return false;
        }

        if (presetName.StartsWith(MelodicPrefix, StringComparison.Ordinal)
            && MelodicByName.TryGetValue(presetName[MelodicPrefix.Length..], out int program))
        {
            preset = new GmPreset(false, program);
            return true;
        }

        if (presetName.StartsWith(DrumKitPrefix, StringComparison.Ordinal))
        {
            string name = presetName[DrumKitPrefix.Length..];
            if (KitByName.TryGetValue(name, out int kit) || TryParseUnnamedKit(name, out kit))
            {
                preset = new GmPreset(true, kit);
                return true;
            }
        }

        return false;
    }

    private static bool TryParseUnnamedKit(string name, out int kit)
    {
        kit = 0;
        return name.StartsWith(UnnamedKitPrefix, StringComparison.Ordinal)
            && int.TryParse(name[UnnamedKitPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out kit)
            && kit <= 127
            && string.Equals(name[UnnamedKitPrefix.Length..], kit.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            && !KitNames.ContainsKey(kit);
    }
}

/// <summary>GM の音色。</summary>
/// <param name="IsDrumKit">ドラムキット（true）か楽器（false）か</param>
/// <param name="Number">音色番号（楽器）またはキット番号（ドラム）。0～127</param>
public readonly record struct GmPreset(bool IsDrumKit, int Number)
{
    /// <summary>音色名（「GM: …」「GMドラム: …」）。</summary>
    public string Name => IsDrumKit ? GmPresets.DrumKitName(Number) : GmPresets.MelodicName(Number);
}
