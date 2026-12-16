using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>押した場所がクリップのどこか（ドラッグで何をするか）。</summary>
public enum ClipPart
{
    /// <summary>クリップの外</summary>
    None,

    /// <summary>本体（左右に動かす）</summary>
    Move,

    /// <summary>左端（始まりを縮める・戻す）</summary>
    TrimStart,

    /// <summary>右端（終わりを縮める・戻す）</summary>
    TrimEnd,

    /// <summary>上端のフェードインのつまみ</summary>
    FadeIn,

    /// <summary>上端のフェードアウトのつまみ</summary>
    FadeOut,

    /// <summary>上端（つまみ以外。上下に動かして音量）</summary>
    Gain,
}

/// <summary>
/// 音声トラックの打ち込み欄（波形の表示）でのクリップの選択・移動・端の伸縮・フェード・音量・分割・削除。
/// 時間軸（表示位置・拡大率・グリッド）はピアノロールと共通にする。
/// どの操作も元に戻せる（<see cref="SequencerDocument.History"/> に積む）。音声ファイルは書き換えない。
/// </summary>
public sealed class AudioClipEditor
{
    /// <summary>打ち込み欄の上端からクリップの上端までの余白（ピクセル）</summary>
    public const double ClipTop = 6;

    /// <summary>クリップの上端のうち、フェード・音量の操作に使う帯の高さ（ピクセル）</summary>
    public const double TopBandPixels = 12;

    /// <summary>端・つまみをつかめる幅（左右それぞれ、ピクセル）</summary>
    public const double HandlePixels = 6;

    /// <summary>音量のドラッグで1ピクセルあたりに変わる量（dB）</summary>
    public const double DbPerPixel = 0.25;

    /// <summary>端を縮めて残す最短の長さ（秒）</summary>
    public const double MinClipSeconds = 0.01;

    private readonly SequencerDocument _doc;
    private readonly PianoRollViewModel _roll;
    private AudioClipRegion? _selected;
    private AudioClipRegion? _dragging;
    private ClipPart _part;
    private double _dragOriginTick;
    private double _dragOriginY;
    private AudioClipState _origin;
    private AudioClipState _preview;

    /// <summary>作成する。</summary>
    /// <param name="document">編集中のデータ</param>
    /// <param name="roll">時間軸を共有するピアノロール</param>
    public AudioClipEditor(SequencerDocument document, PianoRollViewModel roll)
    {
        _doc = document ?? throw new ArgumentNullException(nameof(document));
        _roll = roll ?? throw new ArgumentNullException(nameof(roll));
        _doc.SelectedTrackChanged += (_, _) => Reset();
        _doc.ProjectReplaced += (_, _) => Reset();
    }

    /// <summary>表示を描き直す必要がある</summary>
    public event EventHandler? Invalidated;

    /// <summary>
    /// クリップのファイルの長さ（秒）を返す（読めなければ null）。右端を元の長さより伸ばすときの上限に使う。
    /// 設定がない・読めないときは、右端は今の長さまでしか伸ばせない。
    /// </summary>
    public Func<AudioClipRegion, double?>? SourceSeconds { get; set; }

    /// <summary>選択中のトラックが音声トラックならそのトラック（それ以外は null）</summary>
    public SequencerTrack? Track => _doc.SelectedTrack is { IsAudio: true } track ? track : null;

    /// <summary>選択中のクリップ（削除・元に戻すで消えたら null）</summary>
    public AudioClipRegion? Selected
    {
        get
        {
            if (_selected is null || Track is not { } track)
            {
                return null;
            }

            return track.Clips.Contains(_selected) ? _selected : null;
        }
    }

    /// <summary>ドラッグ中か</summary>
    public bool IsDragging => _dragging is not null;

    /// <summary>ドラッグ中の操作（ドラッグしていなければ None）</summary>
    public ClipPart DraggingPart => _dragging is null ? ClipPart.None : _part;

    /// <summary>表示する値。ドラッグ中のクリップはドラッグ先、それ以外は保存されている値。</summary>
    public AudioClipState Display(AudioClipRegion clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return ReferenceEquals(clip, _dragging) ? _preview : clip.State;
    }

    /// <summary>
    /// 表示する開始位置。ドラッグ中のクリップはドラッグ先（グリッドに合わせた位置）、それ以外は保存されている位置。
    /// </summary>
    public long DisplayStartTick(AudioClipRegion clip) => Display(clip).StartTick;

    /// <summary>表示する終わりの位置（ドラッグ中はドラッグ先からの長さ）。</summary>
    public long DisplayEndTick(AudioClipRegion clip) => EndTick(clip, Display(clip));

    /// <summary>
    /// 画面の x（時間軸の左端から）にあるクリップ。重なっていたら後に置いた（上に描く）ものを返す。なければ null。
    /// </summary>
    public AudioClipRegion? HitTest(double x)
    {
        if (Track is not { } track)
        {
            return null;
        }

        double tick = _roll.XToTick(x);
        for (int i = track.Clips.Count - 1; i >= 0; i--)
        {
            AudioClipRegion clip = track.Clips[i];
            if (tick >= DisplayStartTick(clip) && tick < DisplayEndTick(clip))
            {
                return clip;
            }
        }

        return null;
    }

    /// <summary>
    /// 画面の位置（x は時間軸の左端から、y は打ち込み欄の上端から）がクリップのどこか。
    /// 上端の帯（<see cref="ClipTop"/>＋<see cref="TopBandPixels"/> より上）はフェードのつまみ（インを先に見る）か音量、
    /// それより下は、十分な幅があれば左右の端、それ以外は本体。クリップの外なら None。
    /// </summary>
    public ClipPart PartAt(double x, double y) => HitTest(x) is { } clip ? PartOf(clip, x, y) : ClipPart.None;

    /// <summary>押した。クリップの上なら選んで本体のドラッグ（移動）を始め、何もないところなら選択を外す。</summary>
    /// <returns>クリップを押したら true</returns>
    public bool MouseDown(double x) => Press(x, double.NaN, ClipPart.Move);

    /// <summary>
    /// 押した。クリップの上なら選び、押した場所（<see cref="PartAt"/>）に応じたドラッグを始める。
    /// 何もないところなら選択を外す。
    /// </summary>
    /// <returns>クリップを押したら true</returns>
    public bool MouseDown(double x, double y) => Press(x, y, ClipPart.None);

    /// <summary>
    /// ドラッグ中なら、ドラッグ先を決める（移動・端はグリッドに合わせる。フェードは合わせない。音量は上下の動き）。
    /// </summary>
    public void MouseMove(double x) => MouseMove(x, _dragOriginY);

    /// <summary>ドラッグ中なら、ドラッグ先を決める（y は音量のドラッグで使う）。</summary>
    public void MouseMove(double x, double y)
    {
        if (_dragging is null)
        {
            return;
        }

        double tick = _roll.XToTick(x);
        AudioClipState next = _part switch
        {
            ClipPart.Move => _origin with { StartTick = Math.Max(0, Quantizer.Round(_origin.StartTick + (long)Math.Round(tick - _dragOriginTick), _roll.GridTicks)) },
            ClipPart.TrimStart => TrimStart(tick),
            ClipPart.TrimEnd => TrimEnd(tick),
            ClipPart.FadeIn => _origin with { FadeInSeconds = Math.Clamp(Clock(_dragging).SecondsBetween(_origin.StartTick, tick), 0, _origin.DurationSeconds - _origin.FadeOutSeconds) },
            ClipPart.FadeOut => _origin with { FadeOutSeconds = Math.Clamp(Clock(_dragging).SecondsBetween(tick, Clock(_dragging).TickAfter(_origin.StartTick, _origin.DurationSeconds)), 0, _origin.DurationSeconds - _origin.FadeInSeconds) },
            _ => _origin with { GainDb = Math.Clamp(Math.Round((_origin.GainDb + ((_dragOriginY - y) * DbPerPixel)) * 10) / 10, AudioClipRegion.MinGainDb, AudioClipRegion.MaxGainDb) },
        };
        if (next != _preview)
        {
            _preview = next;
            Invalidate();
        }
    }

    /// <summary>離した。値が変わっていれば確定する（元に戻せる）。</summary>
    /// <returns>変わったら true</returns>
    public bool MouseUp()
    {
        if (_dragging is not { } clip)
        {
            return false;
        }

        _dragging = null;
        bool changed = _preview != clip.State && Track?.Clips.Contains(clip) == true;
        if (changed)
        {
            _doc.History.Execute(_part == ClipPart.Move
                ? new MoveClipCommand(clip, clip.StartTick, _preview.StartTick)
                : new ChangeClipCommand(clip, clip.State, _preview, CommandName(_part)));
        }

        Invalidate();
        return changed;
    }

    /// <summary>ドラッグをやめる（値は変えない）。</summary>
    public void CancelDrag()
    {
        if (_dragging is not null)
        {
            _dragging = null;
            Invalidate();
        }
    }

    /// <summary>
    /// ダブルクリックした。クリップの音量の帯なら、そのクリップを選んで音量を 0 dB に戻す（元に戻せる）。
    /// </summary>
    /// <returns>音量を戻したら true</returns>
    public bool DoubleClick(double x, double y)
    {
        if (HitTest(x) is not { } clip || PartOf(clip, x, y) != ClipPart.Gain)
        {
            return false;
        }

        CancelDrag();
        _selected = clip;
        Invalidate();
        if (clip.GainDb == 0)
        {
            return false;
        }

        _doc.History.Execute(new ChangeClipCommand(clip, clip.State, clip.State with { GainDb = 0 }, CommandName(ClipPart.Gain)));
        return true;
    }

    /// <summary>
    /// 位置 tick でクリップを2つに分ける（元に戻せる）。選択中のクリップが tick をまたいでいればそれを、
    /// なければ tick をまたぐクリップ（重なっていたら上に描くもの）を分け、後半を選ぶ。
    /// tick がクリップの端ちょうど・クリップの外なら何もしない。
    /// </summary>
    /// <returns>分けたら true</returns>
    public bool SplitAt(long tick)
    {
        if (Track is not { } track)
        {
            return false;
        }

        AudioClipRegion? target = Selected is { } selected && Inside(selected, tick)
            ? selected
            : track.Clips.LastOrDefault(c => Inside(c, tick));
        if (target is null)
        {
            return false;
        }

        // 終わりのティックは切り上げなので、tick が終わりより前なら分ける位置は必ず使う長さより前になる
        double seconds = Clock(target).SecondsBetween(target.StartTick, tick);
        CancelDrag();
        var command = new SplitClipCommand(track, target, tick, seconds);
        _doc.History.Execute(command);
        _selected = command.Right;
        Invalidate();
        return true;
    }

    /// <summary>選択中のクリップを削除する（元に戻せる。ファイルは消さない）。</summary>
    /// <returns>削除したら true</returns>
    public bool DeleteSelected()
    {
        if (Track is not { } track || Selected is not { } clip)
        {
            return false;
        }

        CancelDrag();
        _doc.History.Execute(new RemoveClipCommand(track, clip));
        _selected = null;
        Invalidate();
        return true;
    }

    /// <summary>
    /// 画面の x にあるクリップを選ぶ（右クリックのメニュー用。ドラッグは始めない）。クリップがなければ選択を外して null。
    /// </summary>
    public AudioClipRegion? SelectAt(double x)
    {
        CancelDrag();
        _selected = HitTest(x);
        Invalidate();
        return _selected;
    }

    /// <summary>選択を外す。</summary>
    public void ClearSelection()
    {
        _selected = null;
        Invalidate();
    }

    /// <summary>描き直しを知らせる。</summary>
    public void Invalidate() => Invalidated?.Invoke(this, EventArgs.Empty);

    /// <summary>操作の名前（履歴に出す）。</summary>
    internal static string CommandName(ClipPart part) => part switch
    {
        ClipPart.TrimStart or ClipPart.TrimEnd => "音声クリップの長さ変更",
        ClipPart.FadeIn or ClipPart.FadeOut => "音声クリップのフェード",
        _ => "音声クリップの音量",
    };

    /// <summary>
    /// クリップの秒とティックの換算。曲のテンポに合わせないクリップはテンポの変化点を含めた曲の換算（秒で長さを持つので、位置によってティックの長さが変わる）、
    /// 合わせるクリップは元のテンポで一定（Issue #166）
    /// </summary>
    private ClipClock Clock(AudioClipRegion clip) => ClipClock.For(clip, _doc.Project.BuildTempoMap());

    private long EndTick(AudioClipRegion clip, AudioClipState state) =>
        (long)Math.Ceiling(Clock(clip).TickAfter(state.StartTick, Math.Max(0, state.DurationSeconds)) - 1e-6);

    private bool Inside(AudioClipRegion clip, long tick) => tick > clip.StartTick && tick < EndTick(clip, clip.State);

    private ClipPart PartOf(AudioClipRegion clip, double x, double y)
    {
        AudioClipState state = Display(clip);
        double x1 = _roll.TickToX(state.StartTick);
        double x2 = _roll.TickToX(EndTick(clip, state));
        if (y < ClipTop + TopBandPixels)
        {
            ClipClock map = Clock(clip);
            if (Math.Abs(x - _roll.TickToX(map.TickAfter(state.StartTick, state.FadeInSeconds))) <= HandlePixels)
            {
                return ClipPart.FadeIn;
            }

            if (Math.Abs(x - _roll.TickToX(map.TickAfter(state.StartTick, state.DurationSeconds - state.FadeOutSeconds))) <= HandlePixels)
            {
                return ClipPart.FadeOut;
            }

            return ClipPart.Gain;
        }

        bool wide = x2 - x1 > HandlePixels * 3;
        if (wide && x - x1 <= HandlePixels)
        {
            return ClipPart.TrimStart;
        }

        if (wide && x2 - x <= HandlePixels)
        {
            return ClipPart.TrimEnd;
        }

        return ClipPart.Move;
    }

    private bool Press(double x, double y, ClipPart forced)
    {
        _dragging = null;
        AudioClipRegion? hit = HitTest(x);
        _selected = hit;
        if (hit is not null)
        {
            // 押した場所はドラッグを始める前の値で決める
            _part = forced == ClipPart.None ? PartOf(hit, x, y) : forced;
            _dragging = hit;
            _dragOriginTick = _roll.XToTick(x);
            _dragOriginY = y;
            _origin = hit.State;
            _preview = _origin;
        }

        Invalidate();
        return hit is not null;
    }

    /// <summary>
    /// 左端のドラッグ先。グリッドに合わせ、ファイルの頭より前・0 より前・終わりから最短の長さより後には行かない。
    /// 終わりの位置は変えず、使い始めと長さを動かした分だけ変える。
    /// </summary>
    private AudioClipState TrimStart(double tick)
    {
        long start = Quantizer.Round(_origin.StartTick + (long)Math.Round(tick - _dragOriginTick), _roll.GridTicks);
        ClipClock map = Clock(_dragging!);
        long lower = Math.Max(0, (long)Math.Ceiling(map.TickAfter(_origin.StartTick, -_origin.OffsetSeconds) - 1e-6));
        long upper = (long)Math.Floor(map.TickAfter(_origin.StartTick, Math.Max(0, _origin.DurationSeconds - MinClipSeconds)) + 1e-6);
        start = Math.Clamp(start, Math.Min(lower, upper), upper);
        double delta = map.SecondsBetween(_origin.StartTick, start);
        return WithFadesClamped(_origin with
        {
            StartTick = start,
            OffsetSeconds = Math.Max(0, _origin.OffsetSeconds + delta),
            DurationSeconds = _origin.DurationSeconds - delta,
        });
    }

    /// <summary>
    /// 右端のドラッグ先。グリッドに合わせ、最短の長さより短くならず、ファイルの残り（分からなければ今の長さ）より長くならない。
    /// </summary>
    private AudioClipState TrimEnd(double tick)
    {
        ClipClock map = Clock(_dragging!);
        double originEnd = map.TickAfter(_origin.StartTick, _origin.DurationSeconds);
        long end = Quantizer.Round((long)Math.Round(originEnd + (tick - _dragOriginTick)), _roll.GridTicks);
        double max = SourceSeconds?.Invoke(_dragging!) is double source ? source - _origin.OffsetSeconds : _origin.DurationSeconds;
        max = Math.Max(max, _origin.DurationSeconds);
        double duration = Math.Max(Math.Min(map.SecondsBetween(_origin.StartTick, end), max), Math.Min(MinClipSeconds, _origin.DurationSeconds));
        return WithFadesClamped(_origin with { DurationSeconds = duration });
    }

    private static AudioClipState WithFadesClamped(AudioClipState state)
    {
        var temp = new AudioClipRegion { State = state };
        temp.ClampFades();
        return temp.State;
    }

    private void Reset()
    {
        _selected = null;
        _dragging = null;
        Invalidate();
    }
}
