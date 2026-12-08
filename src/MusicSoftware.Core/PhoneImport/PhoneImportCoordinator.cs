using MusicSoftware.Core.Settings;

namespace MusicSoftware.Core.PhoneImport;

/// <summary>
/// 設定（常に受け付けるか・合言葉）と受け取り画面の開閉に合わせて、受け付けを始めたり止めたりする。
/// </summary>
public sealed class PhoneImportCoordinator
{
    private readonly Func<AppSettings> _settings;
    private readonly Action _save;

    /// <summary>作成する。</summary>
    /// <param name="settings">今のアプリ設定</param>
    /// <param name="save">アプリ設定を保存する</param>
    public PhoneImportCoordinator(Func<AppSettings> settings, Action save)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _save = save ?? throw new ArgumentNullException(nameof(save));
    }

    /// <summary>受け付けの本体（作った後に設定する）</summary>
    public PhoneImportService? Service { get; set; }

    /// <summary>受け取り画面が開いているか</summary>
    public bool WindowOpen { get; set; }

    /// <summary>今の合言葉（なければ空文字）</summary>
    public string Key => _settings().PhoneImportKey ?? string.Empty;

    /// <summary>常に受け付ける設定か</summary>
    public bool AlwaysOn => _settings().PhoneImportAlwaysOn;

    /// <summary>今の取り込み先</summary>
    public PhoneImportDestination Destination => _settings().PhoneImportDestination;

    /// <summary>合言葉がなければ作って保存する。作った場合 true。</summary>
    public bool EnsureKey()
    {
        AppSettings s = _settings();
        if (PairingKey.IsValid(s.PhoneImportKey))
        {
            return false;
        }

        s.PhoneImportKey = PairingKey.Generate();
        _save();
        return true;
    }

    /// <summary>合言葉を作り直して保存する（今までの URL・ショートカットは使えなくなる）。</summary>
    public void RegenerateKey()
    {
        _settings().PhoneImportKey = PairingKey.Generate();
        _save();
    }

    /// <summary>起動時：合言葉を用意し、常に受け付ける設定なら受け付けを始める。</summary>
    public void OnStartup()
    {
        EnsureKey();
        if (AlwaysOn)
        {
            Service?.Start();
        }
    }

    /// <summary>設定が変わった：常に受け付けるなら始め、そうでなく画面も閉じていれば止める。</summary>
    public void OnSettingsChanged()
    {
        EnsureKey();
        if (AlwaysOn)
        {
            Service?.Start();
        }
        else if (!WindowOpen)
        {
            Service?.Stop();
        }
    }
}
