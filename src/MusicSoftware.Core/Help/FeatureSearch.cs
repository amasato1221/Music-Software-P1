using System.Globalization;
using System.Text;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Shortcuts;

namespace MusicSoftware.Core.Help;

/// <summary>
/// 「機能を探す」の1項目（Issue #191、詳細設計書 2.9.2）。
/// <see cref="CommandId"/> があれば選ぶとその操作を実行し、なければ <see cref="Location"/> の場所をツアーと同じ枠で囲んで示す。
/// </summary>
/// <param name="Id">項目の名前（ほかと重ならない）</param>
/// <param name="Name">機能の名前</param>
/// <param name="Scope">場所（モードID、またはアプリ全体なら ModeIds.App）</param>
/// <param name="Description">どこにあるか・何ができるか</param>
/// <param name="CommandId">実行するコマンドID（キー割り当ての一覧のもの）。null なら場所を示す</param>
/// <param name="Location">示す場所（<see cref="CommandId"/> が null のとき）</param>
/// <param name="Keywords">名前のほかに探せる言葉（別の呼び方など）</param>
public sealed record FeatureEntry(
    string Id,
    string Name,
    string Scope,
    string Description,
    string? CommandId,
    TourStep? Location,
    IReadOnlyList<string> Keywords);

/// <summary>
/// 「機能を探す」の一覧と絞り込み（Issue #191）。一覧のもとはキー割り当ての <see cref="ShortcutCatalog"/>（キーのある操作）と、
/// キーのないボタン・メニューの機能（<see cref="Features"/>、選ぶと場所を囲んで示す）。
/// </summary>
public static class FeatureSearch
{
    private const string Sampler = ShortcutCatalog.SamplerScope;
    private const string AudioEdit = ShortcutCatalog.AudioEditScope;
    private const string Browser = "browser";

    /// <summary>「機能を探す」を開くコマンドID</summary>
    public const string CommandId = "App.FindFeature";

    /// <summary>
    /// キーのない機能（ボタン・メニューにあるもの）。選ぶとモードを切り替えて場所を囲む。
    /// 画面に見える機能を足したら、ここにも足すと探せるようになる（場所の目印は TourTargets と CoachMark.Id）。
    /// </summary>
    public static IReadOnlyList<FeatureEntry> Features { get; } = new[]
    {
        // アプリ全体（メニュー・ステータスバー）
        Place("app.phoneImport", ModeIds.App, null, TourTargets.ToolsMenu, "スマホから取り込み", "ツール → スマホから取り込み…（同じ Wi-Fi の iPhone から録音を受け取る）", "iPhone", "ボイスメモ", "受け取り"),
        Place("app.dataStorage", ModeIds.App, null, TourTargets.ToolsMenu, "データと容量", "ツール → 設定 → データと容量…（置き場所・容量・設定の初期化と持ち出し）", "容量", "フォルダ", "初期化", "バックアップ"),
        Place("app.outputDevice", ModeIds.App, null, TourTargets.StatusBar, "出力デバイス（スピーカー）の切り替え", "右下のステータスバーの出力先のボタン", "スピーカー", "ヘッドホン", "オーディオインターフェース"),
        Place("app.statusHistory", ModeIds.App, null, TourTargets.StatusBar, "お知らせの履歴", "右下のお知らせを押す・ヘルプ → お知らせの履歴…", "ログ", "エラー"),
        Place("app.guide", ModeIds.App, null, TourTargets.Help, "使い方・説明書（PDF）", "ヘルプ → 使い方… ／ 説明書（PDF）…", "ヘルプ", "マニュアル"),
        Place("app.feedback", ModeIds.App, null, TourTargets.Help, "意見・要望を送る", "ヘルプ → 意見・要望を送る…", "不具合", "報告", "バグ"),
        Place("app.about", ModeIds.App, null, TourTargets.Help, "バージョン情報・ライセンス一覧・更新を確認", "ヘルプ → バージョン情報… ／ 更新を確認", "バージョン", "アップデート", "ライセンス"),

        // プレイヤー
        Place("player.stems", ModeIds.Player, ModeIds.Player, TourTargets.PlayerStems, "パート分離（ボーカル・ドラム・ベースに分ける）", "プレイヤーの「パート分離…」", "ステム", "カラオケ", "ボーカルを消す", "分離"),
        Place("player.url", ModeIds.Player, ModeIds.Player, TourTargets.PlayerUrl, "URL から取り込み（YouTube）", "プレイヤーのプレイリストの「＋ URL」", "YouTube", "ダウンロード", "動画"),
        Place("player.practice", ModeIds.Player, ModeIds.Player, TourTargets.PlayerPractice, "練習（A-B リピート・速度・キー）", "プレイヤーの練習の欄", "ループ", "区間", "テンポ", "半音", "耳コピ"),
        Place("player.equalizer", ModeIds.Player, ModeIds.Player, TourTargets.PlayerEqualizer, "イコライザー", "プレイヤーのイコライザー", "EQ", "低音", "高音"),
        Place("player.playlists", ModeIds.Player, ModeIds.Player, TourTargets.PlayerPlaylists, "プレイリスト", "プレイヤーの右のプレイリスト", "曲の一覧", "M3U"),

        // シンセサイザー
        Place("synth.preset", ModeIds.Synth, ModeIds.Synth, TourTargets.SynthPreset, "シンセの音色（プリセット）", "シンセサイザーの上のプリセット", "音色"),
        Place("synth.sections", ModeIds.Synth, ModeIds.Synth, TourTargets.SynthSections, "シンセの音作り（オシレーター・フィルター・エフェクト）", "シンセサイザーの音作りの欄", "フィルター", "エンベロープ", "LFO", "ユニゾン"),
        Place("synth.capture", ModeIds.Synth, ModeIds.Synth, TourTargets.SynthCapture, "演奏を残す・音を録る", "シンセサイザーの「演奏を残す」「⏺ 音を録る」", "録音", "フレーズ"),

        // シーケンサー
        Place("sequencer.export", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerExport, "音声に書き出し（WAV・MP3・ステム）", "シーケンサーの「ファイル ▾」→ 音声に書き出し…", "書き出す", "エクスポート", "MP3", "WAV", "マスタリング", "ミックスダウン"),
        Place("sequencer.midiFile", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerExport, "MIDI・MusicXML の読み込みと書き出し", "シーケンサーの「ファイル ▾」", "MIDI", "MusicXML", "楽譜", "SMF"),
        Place("sequencer.addTrack", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerAddTrack, "トラックを追加", "シーケンサーの「＋ トラック」", "トラック", "楽器", "音声トラック"),
        Place("sequencer.pianoRoll", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerPianoRoll, "ピアノロール（打ち込み・楽譜・TAB 譜）", "シーケンサーの打ち込み欄", "打ち込み", "ノート", "楽譜", "TAB"),
        Place("sequencer.channelRack", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerChannelRack, "チャンネルラック（ドラムのステップ入力）", "シーケンサーのピアノロールの下", "ドラム", "キック", "ステップ"),
        Place("sequencer.mixer", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerMixer, "ミキサー", "シーケンサーのミキサー", "音量", "パン", "エフェクト", "バス", "オートメーション"),
        Place("sequencer.arrange", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerArrange, "アレンジ画面", "シーケンサーのアレンジの切り替え", "曲の構成", "クリップ"),
        Place("sequencer.markers", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerMarkers, "マーカー・小節の挿入と削除", "シーケンサーの「マーカー ▾」・ルーラーの右クリック", "目印", "小節", "サビ"),
        Place("sequencer.assist", ModeIds.Sequencer, ModeIds.Sequencer, TourTargets.SequencerAssist, "入力補助（コード・定番のコード進行・自動伴奏）", "シーケンサーの右の入力補助パネル", "コード進行", "伴奏", "キー", "スケール"),

        // 録音・エフェクト
        Place("recorder.record", ModeIds.Recorder, ModeIds.Recorder, TourTargets.RecorderRecord, "録音（メトロノーム・カウントイン）", "録音・エフェクトの「⏺ 録音」", "メトロノーム", "カウントイン", "テイク"),
        Place("recorder.effects", ModeIds.Recorder, ModeIds.Recorder, TourTargets.RecorderEffects, "エフェクト（ギターアンプ・ペダルボード）", "録音・エフェクトのエフェクトの欄", "アンプ", "リバーブ", "ディレイ", "VST3", "ギター"),
        Place("recorder.convert", ModeIds.Recorder, ModeIds.Recorder, TourTargets.RecorderConvert, "MP3 に変換", "録音・エフェクトの録音一覧の「MP3 に変換」（Mac 版では使えません）", "変換", "MP3"),
        Place("recorder.meter", ModeIds.Recorder, ModeIds.Recorder, TourTargets.RecorderMeter, "入力のメーター・音割れの確認", "録音・エフェクトのメーター", "レベル", "音割れ", "クリップ"),

        // サンプラー・オーディオ編集・素材ブラウザ
        Place("sampler.pads", Sampler, Sampler, TourTargets.SamplerPads, "サンプラーのパッド", "サンプラーのパッド", "ドラムパッド", "キット", "サンプル"),
        Place("audioedit.open", AudioEdit, AudioEdit, TourTargets.AudioEditOpen, "オーディオ編集（タイミング・音程・切り貼り）", "オーディオ編集の「開く…」", "ピッチ補正", "音程", "タイミング", "切る", "トリム", "フェード"),
        Place("browser.search", Browser, Browser, TourTargets.BrowserSearch, "素材ブラウザ（ループ・キット・プリセットを探す）", "左の素材ブラウザの検索", "ループ", "素材", "サンプル"),
    };

    /// <summary>
    /// 一覧を作る。キー割り当ての操作（モードの切り替えなども含む）と <see cref="Features"/> のうち、
    /// 場所が <paramref name="modeIds"/>（とアプリ全体）にあるものだけ。
    /// </summary>
    /// <param name="catalog">キー割り当ての一覧</param>
    /// <param name="modeIds">使えるモードのID</param>
    public static IReadOnlyList<FeatureEntry> Build(ShortcutCatalog catalog, IReadOnlyCollection<string> modeIds)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(modeIds);
        bool Available(string scope) => scope == ModeIds.App || modeIds.Contains(scope);

        var list = new List<FeatureEntry>();
        foreach (ShortcutCommand command in catalog.Commands.Where(c => Available(c.Scope) && c.Id != CommandId))
        {
            string scopeName = catalog.ScopeName(command.Scope);
            list.Add(new FeatureEntry(command.Id, command.Name, command.Scope, $"{scopeName}の操作", command.Id, null, Array.Empty<string>()));
        }

        list.AddRange(Features.Where(f => Available(f.Scope)));
        return list;
    }

    /// <summary>
    /// 名前の一部で絞り込む。空白で区切った言葉がすべて、名前・別の呼び方・説明・場所の名前のどこかに入っているものだけを返す
    /// （ひらがなとカタカナ、全角と半角、大文字と小文字は同じとみなす）。
    /// 並びは、名前の先頭が合う → 名前に入っている → それ以外、同じなら表示中のモード → アプリ全体 → ほかのモード、最後に一覧の順。
    /// 言葉が空なら全部（同じ並びの決まり）を返す。
    /// </summary>
    /// <param name="entries">一覧</param>
    /// <param name="query">入れた言葉</param>
    /// <param name="currentModeId">表示中のモードID（null はなし）</param>
    /// <param name="scopeName">場所の表示名を返す関数（場所の名前でも探すため。null なら場所の名前では探さない）</param>
    public static IReadOnlyList<FeatureEntry> Filter(IReadOnlyList<FeatureEntry> entries, string? query, string? currentModeId, Func<string, string>? scopeName = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        string[] words = (query ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize)
            .Where(w => w.Length > 0)
            .ToArray();

        var hits = new List<(int Rank, int Place, int Index, FeatureEntry Entry)>();
        for (int i = 0; i < entries.Count; i++)
        {
            FeatureEntry entry = entries[i];
            string name = Normalize(entry.Name);
            string other = Normalize(string.Join(" ", entry.Keywords.Append(entry.Description).Append(scopeName?.Invoke(entry.Scope) ?? string.Empty)));
            if (!words.All(w => name.Contains(w, StringComparison.Ordinal) || other.Contains(w, StringComparison.Ordinal)))
            {
                continue;
            }

            int rank = words.Length == 0 ? 0
                : name.StartsWith(words[0], StringComparison.Ordinal) ? 0
                : words.All(w => name.Contains(w, StringComparison.Ordinal)) ? 1
                : 2;
            int place = entry.Scope == currentModeId ? 0 : entry.Scope == ModeIds.App ? 1 : 2;
            hits.Add((rank, place, i, entry));
        }

        return hits.OrderBy(h => h.Rank).ThenBy(h => h.Place).ThenBy(h => h.Index).Select(h => h.Entry).ToList();
    }

    /// <summary>
    /// 比べるための形にする：全角・半角をそろえ（NFKC）、小文字にし、ひらがなをカタカナにし、空白を除く。
    /// </summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        string folded = text.Normalize(NormalizationForm.FormKC).ToLower(CultureInfo.InvariantCulture);
        var builder = new StringBuilder(folded.Length);
        foreach (char c in folded)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            // ひらがな（ぁ～ゖ）はカタカナ（ァ～ヶ）にする
            builder.Append(c is >= 'ぁ' and <= 'ゖ' ? (char)(c + 0x60) : c);
        }

        return builder.ToString();
    }

    private static FeatureEntry Place(string id, string scope, string? modeId, string targetId, string name, string description, params string[] keywords) =>
        new(id, name, scope, description, null, new TourStep(modeId, targetId, name, description + "にあります。"), keywords);
}
