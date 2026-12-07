namespace MusicSoftware.Core.Modes;

/// <summary>
/// モード1つ分（タブ1つ分）のロジック側の窓口。各モード担当が実装する。
/// </summary>
public interface IModeModule : IDisposable
{
    /// <summary>モードID（"player" / "synth" / "sequencer" / "recorder"。設定の区画名にも使う）</summary>
    string Id { get; }

    /// <summary>タブに表示する名前</summary>
    string DisplayName { get; }

    /// <summary>ツールチップに表示する説明</summary>
    string Description { get; }

    /// <summary>タブの並び順（小さいほど左）</summary>
    int Order { get; }

    /// <summary>実装済みかどうか。false なら「準備中」画面を表示する。</summary>
    bool IsAvailable { get; }

    /// <summary>画面の DataContext にする ViewModel</summary>
    object ViewModel { get; }

    /// <summary>タブが表示されたときに呼ばれる。</summary>
    void OnActivated();

    /// <summary>別のタブへ切り替わったときに呼ばれる（音は止めなくてよい）。</summary>
    void OnDeactivated();

    /// <summary>キー入力。処理した場合は true を返す（シェルのショートカットより先に呼ばれる）。</summary>
    bool HandleKey(KeyInput key);

    /// <summary>アプリを終了してよいか（未保存のデータがあれば確認する）。</summary>
    Task<bool> CanCloseAsync();

    /// <summary>設定を保存する（終了時に呼ばれる）。</summary>
    void SaveState();
}
