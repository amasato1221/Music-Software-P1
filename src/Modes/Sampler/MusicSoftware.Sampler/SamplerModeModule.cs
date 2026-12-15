using MusicSoftware.Audio.Abstractions;
using MusicSoftware.Audio.Midi;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Editing;
using MusicSoftware.Core.Modes;
using MusicSoftware.Core.Services;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sampler.Engine;
using MusicSoftware.Sampler.IO;
using MusicSoftware.Sampler.Kits;
using MusicSoftware.Sampler.ViewModels;

namespace MusicSoftware.Sampler;

/// <summary>
/// サンプラーモード本体。<see cref="ISynthesizerFactory"/> も実装しているため、
/// App がシーケンサー用の楽器の作成元としてつなぐ（保存したキットを「サンプラー: 名前 (パッド)」などの音色で選べる）。
/// <see cref="IAssetProvider"/> と <see cref="IAssetLoadTarget"/> も実装しているため、
/// 素材ブラウザにキットの一覧を知らせ、素材ブラウザからキット・音声ファイルを読み込める。
/// </summary>
public sealed class SamplerModeModule : IModeModule, IUndoableMode, ISynthesizerFactory, IAssetProvider, IAssetLoadTarget, IAudioImportTarget, ISoundSourceMode, IUnsavedChangesMode, IFileCommandMode
{
    private readonly ModeContext _context;
    private readonly KitRepository _kits;
    private readonly SamplerEngine _engine;
    private readonly IDisposable? _output;
    private bool _midiSubscribed;
    private bool _disposed;

    /// <summary>作成する。音源を共通ミキサーへつなぎ、前回のキットを開く。</summary>
    public SamplerModeModule(ModeContext context, KitRepository kits, ISampleFileDecoder decoder)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _kits = kits ?? throw new ArgumentNullException(nameof(kits));
        ArgumentNullException.ThrowIfNull(decoder);
        _engine = new SamplerEngine(kits);
        SamplerViewModel = new SamplerViewModel(
            _engine,
            kits,
            decoder,
            context.Dialogs,
            context.Status,
            context.Dispatcher,
            context.AudioInput,
            context.Settings.Load<SamplerSettings>(SamplerMode.Id));

        try
        {
            _output = context.AudioOutput.AddSource(_engine, SamplerMode.DisplayName);
        }
        catch (Exception ex)
        {
            // 出力デバイスがなくても画面は使えるようにする
            context.Logger.Error("サンプラーの音を出力へつなげませんでした", ex);
            context.Status.ReportError("サンプラーの音を出力へつなげませんでした");
        }
    }

    /// <inheritdoc />
    public string Id => SamplerMode.Id;

    /// <inheritdoc />
    public string DisplayName => SamplerMode.DisplayName;

    /// <inheritdoc />
    public string Description => SamplerMode.Description;

    /// <inheritdoc />
    public int Order => SamplerMode.Order;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public object ViewModel => SamplerViewModel;

    /// <summary>画面の ViewModel</summary>
    public SamplerViewModel SamplerViewModel { get; }

    /// <inheritdoc />
    public UndoHistory History => SamplerViewModel.History;

    /// <summary>この画面で鳴らす音源（確認用）</summary>
    internal SamplerEngine Engine => _engine;

    /// <inheritdoc />
    public void OnActivated()
    {
        // MIDI キーボードは表示中のモードだけが受け取る
        if (!_midiSubscribed)
        {
            _context.MidiInput.MessageReceived += OnMidiMessage;
            _midiSubscribed = true;
        }
    }

    /// <inheritdoc />
    public void OnDeactivated()
    {
        UnsubscribeMidi();

        // 別のタブでキーを離しても届かないため止める。録音デバイスもほかのモードへ譲る
        SamplerViewModel.ReleaseAll();
        SamplerViewModel.StopRecordingIfNeeded();
    }

    /// <summary>
    /// キットはアプリが決めた場所に名前で保存するため、「最近使ったファイル」には記録しない（いつも発生しない）。
    /// </summary>
    public event EventHandler<string>? FileUsed
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public string? FileCommandName(FileCommand command) => command switch
    {
        FileCommand.New or FileCommand.Save => "キット",
        FileCommand.Open => "選んだキット",
        _ => null,
    };

    /// <inheritdoc />
    public bool CanExecuteFileCommand(FileCommand command) => KitCommand(command).CanExecute(null);

    /// <inheritdoc />
    public void ExecuteFileCommand(FileCommand command) => KitCommand(command).Execute(null);

    /// <inheritdoc />
    public bool OpenRecentFile(string path) => false;

    /// <inheritdoc />
    public bool HandleKey(KeyInput key) => SamplerViewModel.HandleKey(key);

    // 新規・開く（一覧で選んだキット）・保存は、画面のボタンと同じコマンドを使う（録音中は押せない）
    private RelayCommand KitCommand(FileCommand command) => command switch
    {
        FileCommand.New => SamplerViewModel.NewKitCommand,
        FileCommand.Open => SamplerViewModel.LoadKitCommand,
        _ => SamplerViewModel.SaveKitCommand,
    };

    /// <inheritdoc />
    public Task<bool> CanCloseAsync() => Task.FromResult(SamplerViewModel.ConfirmSaveChanges());

    /// <inheritdoc />
    public string? UnsavedName => SamplerViewModel.UnsavedName;

    /// <inheritdoc />
    public Task<bool> SaveChangesAsync() => Task.FromResult(SamplerViewModel.SaveCurrentKit());

    /// <inheritdoc />
    public void SaveState() => _context.Settings.Save(SamplerMode.Id, SamplerViewModel.CreateSettings());

    /// <inheritdoc />
    public ISynthesizer Create(string? presetName = null)
    {
        var engine = new SamplerEngine(_kits);
        if (presetName is not null)
        {
            engine.LoadPreset(presetName);
        }

        return engine;
    }

    /// <inheritdoc />
    public void ImportAudioFiles(IReadOnlyList<string> filePaths) => SamplerViewModel.LoadFilesIntoPads(filePaths);

    /// <inheritdoc />
    public string AssetSourceName => SamplerMode.DisplayName;

    /// <inheritdoc />
    string IAssetLoadTarget.ModeId => SamplerMode.Id;

    /// <inheritdoc />
    public IReadOnlyList<AssetReference> ListAssets() =>
        _kits.ListKits()
            .Select(k => new AssetReference(AssetKind.SamplerKit, k, null, KitRepository.ToPresetName(k, SamplerPlayStyle.Pads)))
            .ToArray();

    /// <inheritdoc />
    public string? GetLoadLabel(AssetKind kind) => kind switch
    {
        AssetKind.SamplerKit => "サンプラーで開く",
        _ when AssetKinds.IsAudio(kind) => "サンプラーのパッドへ",
        _ => null,
    };

    /// <inheritdoc />
    public bool LoadAsset(AssetReference asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (asset.Kind == AssetKind.SamplerKit)
        {
            return SamplerViewModel.OpenKit(asset.Name);
        }

        return AssetKinds.IsAudio(asset.Kind) && asset.FilePath is not null && SamplerViewModel.LoadFileToSelectedPad(asset.FilePath);
    }

    /// <summary>鍵盤・パッドを押している間だけ鳴る音なので、ステータスバーの「再生中」には出さない（詳細設計書 2.21）。</summary>
    public bool IsSounding => false;

    /// <inheritdoc />
    public event EventHandler? SoundingChanged
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public void StopSound()
    {
        // 押しているキー・パッドと鳴っている音をすべて止める。サンプルの録音は止めない
        SamplerViewModel.ReleaseAll();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnsubscribeMidi();
        SamplerViewModel.StopRecordingIfNeeded();
        _output?.Dispose();
        _engine.Dispose();
    }

    private void OnMidiMessage(object? sender, MidiMessage message) => SamplerViewModel.HandleMidi(message);

    private void UnsubscribeMidi()
    {
        if (_midiSubscribed)
        {
            _context.MidiInput.MessageReceived -= OnMidiMessage;
            _midiSubscribed = false;
        }
    }
}
