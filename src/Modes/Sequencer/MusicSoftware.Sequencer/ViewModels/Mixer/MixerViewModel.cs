using System.Collections.ObjectModel;
using MusicSoftware.Audio.Dsp;
using MusicSoftware.Audio.Effects;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Mixing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels.Mixer;

/// <summary>
/// ミキサー画面の状態。トラックとバスの帯（チャンネルストリップ）を並べ、
/// 画面の幅に入りきらない分はページで切り替える（横スクロールは使わない）。マスターは常に右端に出す。
/// 値はすべてプロジェクト（<see cref="SequencerDocument"/>）に直接書き、変更を知らせて再生に反映させる。
/// </summary>
public sealed class MixerViewModel : ObservableObject
{
    private readonly SequencerDocument _document;
    private readonly Func<string, IEffect?> _createEffect;
    private int _stripsPerPage = 8;
    private int _pageIndex;
    private InsertSlotViewModel? _selectedInsert;

    /// <summary>作成する。</summary>
    /// <param name="document">編集中のデータ</param>
    /// <param name="createEffect">種類のIDからエフェクトを作る（つまみの範囲を調べるため）</param>
    /// <param name="effectTypes">追加できるエフェクトの種類</param>
    public MixerViewModel(SequencerDocument document, Func<string, IEffect?> createEffect, IReadOnlyList<EffectTypeInfo> effectTypes)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _createEffect = createEffect ?? throw new ArgumentNullException(nameof(createEffect));
        EffectTypes = effectTypes ?? throw new ArgumentNullException(nameof(effectTypes));
        Master = new MixerStripViewModel(this, MixerStripKind.Master, 0);
        AddBusCommand = new RelayCommand(AddBus, () => Project.Mixer.Buses.Count < MixerSettings.MaxBuses);
        PreviousPageCommand = new RelayCommand(() => PageIndex--, () => PageIndex > 0);
        NextPageCommand = new RelayCommand(() => PageIndex++, () => PageIndex < PageCount - 1);
        CloseInsertCommand = new RelayCommand(() => SelectedInsert = null);
        Refresh();
    }

    /// <summary>
    /// トラックのつまみ（音量・パン・送り・インサート）を画面で動かした。オートメーションの記録に使う。
    /// 値は 0～1 の正規化値、ID はオートメーションと共通（<see cref="MixerParameterIds"/>）。
    /// </summary>
    public event EventHandler<MixerKnobChangedEventArgs>? KnobChanged;

    /// <summary>トラックとバスの帯（トラック、バスの順）</summary>
    public ObservableCollection<MixerStripViewModel> Strips { get; } = new();

    /// <summary>今のページに出す帯</summary>
    public ObservableCollection<MixerStripViewModel> VisibleStrips { get; } = new();

    /// <summary>マスターの帯</summary>
    public MixerStripViewModel Master { get; }

    /// <summary>追加できるエフェクトの種類</summary>
    public IReadOnlyList<EffectTypeInfo> EffectTypes { get; }

    /// <summary>グループの選択肢（0=なし）</summary>
    public IReadOnlyList<KeyValuePair<int, string>> GroupChoices { get; } =
        Enumerable.Range(0, SequencerTrack.MaxGroup + 1).Select(g => new KeyValuePair<int, string>(g, g == 0 ? "なし" : $"G{g}")).ToArray();

    /// <summary>バスを追加する</summary>
    public RelayCommand AddBusCommand { get; }

    /// <summary>前のページ</summary>
    public RelayCommand PreviousPageCommand { get; }

    /// <summary>次のページ</summary>
    public RelayCommand NextPageCommand { get; }

    /// <summary>エフェクトの調整欄を閉じる</summary>
    public RelayCommand CloseInsertCommand { get; }

    /// <summary>1ページに出す帯の数（画面の幅から決める。1以上）</summary>
    public int StripsPerPage
    {
        get => _stripsPerPage;
        set
        {
            if (SetProperty(ref _stripsPerPage, Math.Max(1, value)))
            {
                UpdatePage();
            }
        }
    }

    /// <summary>今のページ（0から）</summary>
    public int PageIndex
    {
        get => _pageIndex;
        set
        {
            int page = Math.Clamp(value, 0, PageCount - 1);
            if (SetProperty(ref _pageIndex, page))
            {
                UpdatePage();
            }
        }
    }

    /// <summary>ページ数（1以上）</summary>
    public int PageCount => Math.Max(1, (Strips.Count + _stripsPerPage - 1) / _stripsPerPage);

    /// <summary>ページが2つ以上あるか（切り替えボタンを出す）</summary>
    public bool HasPages => PageCount > 1;

    /// <summary>「1 / 2」の形のページ表示</summary>
    public string PageText => $"{_pageIndex + 1} / {PageCount}";

    /// <summary>調整中のインサート（null なら調整欄を閉じる）</summary>
    public InsertSlotViewModel? SelectedInsert
    {
        get => _selectedInsert;
        set
        {
            if (SetProperty(ref _selectedInsert, value))
            {
                OnPropertyChanged(nameof(HasSelectedInsert));
            }
        }
    }

    /// <summary>調整中のインサートがあるか</summary>
    public bool HasSelectedInsert => _selectedInsert is not null;

    /// <summary>プロジェクト</summary>
    internal SequencerProject Project => _document.Project;

    /// <summary>
    /// プロジェクトに合わせて表示を作り直す（データが変わったときに呼ぶ）。
    /// トラックやバスの数・並びが同じなら帯は作り直さずに値だけ更新する。
    /// </summary>
    public void Refresh()
    {
        SequencerProject project = Project;
        bool same = Strips.Count == project.Tracks.Count + project.Mixer.Buses.Count
            && Strips.Take(project.Tracks.Count).Select(s => s.Track).SequenceEqual(project.Tracks)
            && Strips.Skip(project.Tracks.Count).Select(s => s.Bus).SequenceEqual(project.Mixer.Buses);
        if (!same)
        {
            Strips.Clear();
            for (int i = 0; i < project.Tracks.Count; i++)
            {
                Strips.Add(new MixerStripViewModel(this, MixerStripKind.Track, i));
            }

            for (int b = 0; b < project.Mixer.Buses.Count; b++)
            {
                Strips.Add(new MixerStripViewModel(this, MixerStripKind.Bus, b));
            }
        }

        foreach (MixerStripViewModel strip in Strips)
        {
            strip.Refresh();
        }

        Master.Refresh();
        if (_selectedInsert is not null && !Strips.Append(Master).SelectMany(s => s.Inserts).Any(i => i.Slot == _selectedInsert.Slot))
        {
            SelectedInsert = null;
        }

        AddBusCommand.RaiseCanExecuteChanged();
        UpdatePage();
    }

    /// <summary>メーターを更新する。表示は急に下がらないよう、少しずつ下げる。</summary>
    public void UpdateMeters(MixerMeters meters)
    {
        ArgumentNullException.ThrowIfNull(meters);
        int tracks = Project.Tracks.Count;
        for (int i = 0; i < Strips.Count; i++)
        {
            MixerStripViewModel strip = Strips[i];
            float[] source = strip.Kind == MixerStripKind.Track ? meters.Channels : meters.Buses;
            int index = strip.Kind == MixerStripKind.Track ? i : i - tracks;
            strip.SetMeter(index < source.Length ? source[index] : 0f);
        }

        Master.SetMeter(meters.Master);
    }

    /// <summary>メーターの表示値（0～1）を求める。新しい値が低いときは前の値から少しずつ下げる。</summary>
    internal static double NextMeter(double previous, float peak)
    {
        double ratio = LevelMeter.ToRatio(LevelMeter.ToDb(peak));
        return Math.Max(ratio, previous - 0.05);
    }

    /// <summary>トラックのつまみが動いたことを知らせる。</summary>
    internal void NotifyKnob(SequencerTrack track, string parameterId, double normalized) =>
        KnobChanged?.Invoke(this, new MixerKnobChangedEventArgs(track, parameterId, normalized));

    /// <summary>帯の値が変わった（保存が必要になり、再生に反映される）。</summary>
    internal void NotifyChanged() => _document.MarkSettingsChanged();

    /// <summary>エフェクトの種類の表示名（知らない種類は ID のまま）。</summary>
    internal string EffectName(string typeId) => EffectTypes.FirstOrDefault(t => t.TypeId == typeId)?.Name ?? typeId;

    /// <summary>つまみの範囲を調べるためにエフェクトを作る（知らない種類は null）。</summary>
    internal IEffect? CreateEffect(string typeId) => _createEffect(typeId);

    private void AddBus()
    {
        // 上限はコマンドの実行可否で確かめてある
        MixerEditing.AddBus(Project);
        NotifyChanged();
    }

    private void UpdatePage()
    {
        if (_pageIndex > PageCount - 1)
        {
            _pageIndex = PageCount - 1;
            OnPropertyChanged(nameof(PageIndex));
        }

        var visible = Strips.Skip(_pageIndex * _stripsPerPage).Take(_stripsPerPage).ToList();
        if (!VisibleStrips.SequenceEqual(visible))
        {
            VisibleStrips.Clear();
            foreach (MixerStripViewModel strip in visible)
            {
                VisibleStrips.Add(strip);
            }
        }

        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(HasPages));
        OnPropertyChanged(nameof(PageText));
        PreviousPageCommand.RaiseCanExecuteChanged();
        NextPageCommand.RaiseCanExecuteChanged();
    }
}

/// <summary>トラックのつまみが動いたときの情報。</summary>
/// <param name="Track">トラック</param>
/// <param name="ParameterId">ID（"track.volume" など）</param>
/// <param name="Normalized">0～1 の正規化値</param>
public sealed record MixerKnobChangedEventArgs(SequencerTrack Track, string ParameterId, double Normalized);
