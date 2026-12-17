using MusicSoftware.Core.Files;
using MusicSoftware.Core.PhoneImport;
using MusicSoftware.Core.Update;

namespace MusicSoftware.Core.Settings;

/// <summary>アプリ全体の設定（区画 "app"）。</summary>
public sealed class AppSettings
{
    /// <summary>最後に開いていたモードID</summary>
    public string? LastModeId { get; set; }

    /// <summary>ウィンドウの位置と大きさ</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>モード画面とパネルの配置（ドッキング部品が書き出した XML。null は初期配置）</summary>
    public string? DockLayout { get; set; }

    /// <summary><see cref="DockLayout"/> の形式の版（Layout.DockLayoutPlan.CurrentVersion と違えば使わない）</summary>
    public int DockLayoutVersion { get; set; }

    /// <summary>出力デバイスID（null は既定のデバイス）</summary>
    public string? OutputDeviceId { get; set; }

    /// <summary>出力のバッファ（ミリ秒）。小さいほど遅延が少ないが音切れしやすい。</summary>
    public int BufferMs { get; set; } = 50;

    /// <summary>出力の方式（標準＝共有モード／低遅延＝排他モード）。排他モードは Windows のみ。</summary>
    public AudioOutputMode OutputMode { get; set; } = AudioOutputMode.Shared;

    /// <summary>ASIO ドライバーの名前（出力の方式が ASIO のときに使う。null は最初のドライバー）</summary>
    public string? AsioDriverName { get; set; }

    /// <summary>音割れを防ぐか（出口のリミッター、Issue #246）。初期値 true。</summary>
    public bool OutputLimiter { get; set; } = true;

    /// <summary>MIDI 入力デバイス名（null はつながっているすべての機器。名前はその機器だけ）</summary>
    public string? MidiInputDevice { get; set; }

    /// <summary>起動時に自動で更新を確認するか</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>更新を受け取る系統（既定は安定版。開発者版はプレビュー版も受け取る）</summary>
    public UpdateChannel UpdateChannel { get; set; } = UpdateChannel.Stable;

    /// <summary>最後に「この版の変更点」を確認した版（記録がなければ null）</summary>
    public string? LastSeenVersion { get; set; }

    /// <summary>見た（案内した）新機能ツアーの項目の名前（Help.WhatsNewTourItem.Id。記録がなければ null）</summary>
    public List<string>? SeenWhatsNewTourIds { get; set; }

    /// <summary>初回起動の「ようこそ」画面を出したことがあるか</summary>
    public bool WelcomeShown { get; set; }

    /// <summary>不具合の情報を作成者へ送るか（null はまだ聞いていない）</summary>
    public bool? SendCrashReports { get; set; }

    /// <summary>キー割り当て（初期値から変えたものだけ。コマンドID → "Ctrl+Z|Ctrl+Y"、空文字は「なし」）</summary>
    public Dictionary<string, string>? KeyBindings { get; set; }

    /// <summary>MIDI コマンドの割り当て（コマンドID → "CC:0:20" など）</summary>
    public Dictionary<string, string>? MidiBindings { get; set; }

    /// <summary>最近使ったファイル（新しい順、モードをまたいで10件まで）</summary>
    public List<RecentFileEntry>? RecentFiles { get; set; }

    /// <summary>表示の大きさ（百分率。90/100/125/150。メイン画面全体にかける。<see cref="UiScale"/>）</summary>
    public int UiScalePercent { get; set; } = UiScale.DefaultPercent;

    /// <summary>スマホから受け取った録音を入れる先</summary>
    public PhoneImportDestination PhoneImportDestination { get; set; } = PhoneImportDestination.Recorder;

    /// <summary>アプリの起動中は、受け取り画面を開いていなくてもスマホから受け付けるか</summary>
    public bool PhoneImportAlwaysOn { get; set; }

    /// <summary>スマホから送るときの合言葉（初回に自動で作る）</summary>
    public string? PhoneImportKey { get; set; }

    /// <summary>保存していない作業を自動保存する間隔（分）。0 は自動保存しない（Recovery.AutoSaveIntervalChoice）</summary>
    public int AutoSaveMinutes { get; set; } = Recovery.AutoSaveIntervalChoice.DefaultMinutes;

    /// <summary>時間のかかる処理が終わったとき、アプリが手前になければタスクバー（Mac は Dock）で知らせるか（Issue #181）</summary>
    public bool NotifyWhenTaskFinished { get; set; } = true;

    /// <summary>バッファの選択肢（ミリ秒）</summary>
    public static IReadOnlyList<int> BufferChoices { get; } = new[] { 20, 30, 50, 80, 100, 150, 200 };
}

/// <summary>ウィンドウの位置と大きさ。</summary>
public sealed class WindowPlacement
{
    /// <summary>左端</summary>
    public double Left { get; set; }

    /// <summary>上端</summary>
    public double Top { get; set; }

    /// <summary>幅</summary>
    public double Width { get; set; }

    /// <summary>高さ</summary>
    public double Height { get; set; }

    /// <summary>最大化していたか</summary>
    public bool Maximized { get; set; }
}
