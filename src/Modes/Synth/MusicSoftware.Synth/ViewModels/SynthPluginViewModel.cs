using System.Collections.ObjectModel;
using MusicSoftware.Audio.Plugins;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using NAudio.Wave;

namespace MusicSoftware.Synth.ViewModels;

/// <summary>
/// シンセ画面の「VST3 楽器」欄。選んだ VST3 の楽器を読み込んで共通ミキサーへつなぎ、
/// 使っている間は鍵盤・PC キーボード・MIDI キーボードの音を内蔵シンセの代わりにこちらへ送る（送り分けは <see cref="SynthViewModel"/>）。
/// 読み込み・画面は UI スレッドから操作する。<see cref="Active"/> はどのスレッドから読んでもよい。
/// </summary>
public sealed class SynthPluginViewModel : ObservableObject, IDisposable
{
    private readonly IVst3Host _host;
    private readonly Func<ISampleProvider, IDisposable> _connect;
    private readonly IStatusReporter _status;
    private volatile Vst3Instrument? _active;
    private IDisposable? _output;
    private Vst3PluginInfo? _selected;
    private bool _disposed;

    /// <summary>作成する。前回使っていた楽器があれば読み込み直す。</summary>
    /// <param name="host">VST3 ホスト</param>
    /// <param name="connect">楽器の音を共通ミキサーへつなぐ（戻り値を Dispose すると外れる）</param>
    /// <param name="status">ステータスバー</param>
    /// <param name="saved">前回使っていた楽器（なければ null）</param>
    public SynthPluginViewModel(IVst3Host host, Func<ISampleProvider, IDisposable> connect, IStatusReporter status, Vst3PluginReference? saved)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _connect = connect ?? throw new ArgumentNullException(nameof(connect));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        RescanCommand = new RelayCommand(() => Rescan(true), () => IsAvailable);
        UseCommand = new RelayCommand(() => Use(Vst3PluginReference.From(_selected!)), () => IsAvailable && _selected is not null);
        UseBuiltInCommand = new RelayCommand(UseBuiltIn, () => IsUsing);
        OpenEditorCommand = new RelayCommand(OpenEditor, () => IsUsing);
        Rescan(false);
        if (IsAvailable && saved is { IsValid: true })
        {
            Use(saved);
        }
    }

    /// <summary>使う楽器が変わった（内蔵シンセ ⇔ VST3、VST3 どうし）。</summary>
    public event EventHandler? ActiveChanged;

    /// <summary>この環境で VST3 を使えるか（使えなければ欄を出さない）</summary>
    public bool IsAvailable => _host.IsAvailable;

    /// <summary>インストール済みの VST3 プラグイン</summary>
    public ObservableCollection<Vst3PluginInfo> Plugins { get; } = new();

    /// <summary>一覧で選んでいるプラグイン</summary>
    public Vst3PluginInfo? SelectedPlugin
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value))
            {
                UseCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>使っている VST3 楽器（内蔵シンセなら null）</summary>
    public Vst3Instrument? Active => _active;

    /// <summary>VST3 楽器を使っているか</summary>
    public bool IsUsing => _active is not null;

    /// <summary>表示（「VST3: 名前 を使用中」または「内蔵シンセを使用中」）</summary>
    public string ActiveText => _active is { } a ? $"{a.PresetName} を使用中" : "内蔵シンセを使用中";

    /// <summary>探し直す</summary>
    public RelayCommand RescanCommand { get; }

    /// <summary>選んだプラグインを楽器として使う</summary>
    public RelayCommand UseCommand { get; }

    /// <summary>内蔵シンセに戻す</summary>
    public RelayCommand UseBuiltInCommand { get; }

    /// <summary>使っている楽器の画面を開く</summary>
    public RelayCommand OpenEditorCommand { get; }

    /// <summary>保存用の情報（内蔵シンセなら null）。今の設定を含む。</summary>
    public Vst3PluginReference? CreateSettings() => _active?.ToReference();

    /// <summary>楽器を外して閉じる。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Release();
    }

    private void Rescan(bool report)
    {
        if (!IsAvailable)
        {
            return;
        }

        IReadOnlyList<Vst3PluginInfo> found;
        try
        {
            found = _host.Scan();
        }
        catch (Exception ex)
        {
            // 探せなくても内蔵シンセは使えるので、知らせるだけにする
            _status.ReportError(FailureExplainer.Short("VST3 プラグインを探せませんでした", ex), FailureExplainer.TechnicalDetail(ex));
            found = Array.Empty<Vst3PluginInfo>();
        }

        string? selectedPath = _selected?.Path;
        Plugins.Clear();
        foreach (Vst3PluginInfo info in found)
        {
            Plugins.Add(info);
        }

        SelectedPlugin = Plugins.FirstOrDefault(p => p.Path == selectedPath) ?? Plugins.FirstOrDefault();
        if (report)
        {
            _status.Report(Plugins.Count == 0 ? "VST3 プラグインが見つかりませんでした。" : $"VST3 プラグインが {Plugins.Count} 個見つかりました。");
        }
    }

    /// <summary>楽器を読み込んでつなぎ、今の楽器と入れ替える。失敗したら今の楽器のまま。</summary>
    private void Use(Vst3PluginReference reference)
    {
        var instrument = new Vst3Instrument(_host, reference);
        if (!instrument.EnsureLoaded())
        {
            _status.Report($"{instrument.Name}：{instrument.LastError}");
            instrument.Dispose();
            return;
        }

        IDisposable output;
        try
        {
            output = _connect(instrument);
        }
        catch (Exception ex)
        {
            // 出力デバイスがないなど。楽器は閉じて今のまま
            _status.ReportError(FailureExplainer.Short($"{instrument.Name} の音を出力へつなげませんでした", ex), FailureExplainer.TechnicalDetail(ex));
            instrument.Dispose();
            return;
        }

        Release();
        _output = output;
        _active = instrument;
        if (instrument.LastError is { } warning)
        {
            _status.Report($"{instrument.Name}：{warning}");
        }

        Changed();
    }

    private void UseBuiltIn()
    {
        Release();
        Changed();
    }

    private void OpenEditor()
    {
        Vst3Instrument instrument = _active!;
        try
        {
            if (!_host.ShowEditor(instrument.Instance!, $"シンセ - {instrument.Name}"))
            {
                _status.Report($"{instrument.Name} には画面がありません。");
            }
        }
        catch (Exception ex)
        {
            _status.ReportError(FailureExplainer.Short("画面を開けませんでした", ex), FailureExplainer.TechnicalDetail(ex));
        }
    }

    /// <summary>今の楽器を出力から外して閉じる。</summary>
    private void Release()
    {
        Vst3Instrument? old = _active;
        _active = null;
        _output?.Dispose();
        _output = null;
        old?.Dispose();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Active));
        OnPropertyChanged(nameof(IsUsing));
        OnPropertyChanged(nameof(ActiveText));
        UseBuiltInCommand.RaiseCanExecuteChanged();
        OpenEditorCommand.RaiseCanExecuteChanged();
        ActiveChanged?.Invoke(this, EventArgs.Empty);
    }
}
