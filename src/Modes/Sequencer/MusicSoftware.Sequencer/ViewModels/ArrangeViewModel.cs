using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Arrangement;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>アレンジ画面のどの欄か。</summary>
public enum ArrangeArea
{
    /// <summary>どこでもない（左上の角・大きさ不足・行のない所）</summary>
    None,

    /// <summary>ルーラー（再生位置・ループ範囲）</summary>
    Ruler,

    /// <summary>マーカーの帯（Issue #163）</summary>
    MarkerLane,

    /// <summary>コードトラックの帯</summary>
    ChordLane,

    /// <summary>行の頭（トラック名）</summary>
    Header,

    /// <summary>行の時間軸（帯）</summary>
    Timeline,
}

/// <summary>アレンジ画面の 1 点が何に当たったか。</summary>
/// <param name="Area">欄</param>
/// <param name="Row">行の番号（行の頭・時間軸の欄で行があるときだけ。ほかは -1）</param>
/// <param name="Region">時間軸の欄で当たった帯（なければ null）</param>
public sealed record ArrangeHit(ArrangeArea Area, int Row, ArrangeRegion? Region);

/// <summary>
/// アレンジ画面（Issue #160。全トラックを 1 行ずつ時間軸に並べて曲全体を見る。第 1 段階は表示だけで編集しない）の状態。
/// 座標の計算・欄の判定・拡大・スクロールをここで行い、画面の部品（WPF／Mac）は描画とマウスの受け渡しだけを行う。
/// 画面の配置（上から ルーラー → コードトラック → 行、左に行の頭）は WPF 版と Mac 版で同じ。
/// </summary>
public sealed class ArrangeViewModel : ObservableObject
{
    /// <summary>行の頭（トラック名）の幅</summary>
    public const double HeaderWidth = 150;

    /// <summary>ルーラーの高さ</summary>
    public const double RulerHeight = 24;

    /// <summary>コードトラックの帯の高さ</summary>
    public const double ChordLaneHeight = 20;

    /// <summary>マーカーの帯の高さ（ルーラーとコードトラックの間。Issue #163）</summary>
    public const double MarkerLaneHeight = 18;

    /// <summary>1 行の高さ</summary>
    public const double RowHeight = 44;

    /// <summary>拡大率の下限（1 ティックあたりのピクセル）</summary>
    public const double MinPixelsPerTick = 0.0005;

    /// <summary>拡大率の上限</summary>
    public const double MaxPixelsPerTick = 0.5;

    /// <summary>時間軸の長さの最小（小節）。空の曲でも 8 小節は見せる</summary>
    public const int MinContentBars = 8;

    /// <summary>曲の終わりの後ろに足す余白（小節）</summary>
    public const int TailBars = 4;

    private readonly SequencerDocument _document;
    private IReadOnlyList<ArrangeRow>? _rows;
    private double _pixelsPerTick = 0.05;
    private double _scrollTick;
    private double _topOffset;
    private double _timelineWidth;
    private double _rowsHeight;
    private bool _isFitToWidth = true;

    /// <summary>作成する。</summary>
    public ArrangeViewModel(SequencerDocument document)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        document.Changed += (_, _) => Invalidate();
        document.ProjectReplaced += (_, _) =>
        {
            _topOffset = 0;
            _isFitToWidth = true;
            Invalidate();
        };
        document.SelectedTrackChanged += (_, _) => Invalidated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>表示を描き直す必要がある（データ・拡大率・スクロール・選択が変わった）</summary>
    public event EventHandler? Invalidated;

    /// <summary>編集中の曲</summary>
    public SequencerProject Project => _document.Project;

    /// <summary>選択中のトラックの番号（なければ -1）</summary>
    public int SelectedTrackIndex => _document.SelectedTrackIndex;

    /// <summary>小節とティックの換算</summary>
    public BarTimeline Timeline => BarTimeline.For(Project);

    /// <summary>行（トラックの並び順。データが変わったら作り直す）</summary>
    public IReadOnlyList<ArrangeRow> Rows => _rows ??= ArrangeRows.Build(Project);

    /// <summary>
    /// 時間軸の長さ（ティック）。曲の終わり・ループの終わり・コードトラックの終わり・マーカーのうち最も後ろに
    /// <see cref="TailBars"/> 小節を足し、小節の頭に切り上げたもの（<see cref="MinContentBars"/> 小節より短くしない）。
    /// </summary>
    public long ContentTicks
    {
        get
        {
            SequencerProject project = Project;
            BarTimeline timeline = Timeline;
            long chordEnd = project.ChordTrack.Select(c => c.EndTick).DefaultIfEmpty(0).Max();
            long markerEnd = project.Markers.Select(m => m.Tick + 1).DefaultIfEmpty(0).Max();
            long end = Math.Max(Math.Max(Math.Max(project.EndTick, project.Loop.EndTick), chordEnd), markerEnd);
            long withTail = timeline.CeilingToBar(end) + (TailBars * timeline.TicksPerBar);
            return Math.Max(withTail, MinContentBars * timeline.TicksPerBar);
        }
    }

    /// <summary>拡大率（1 ティックあたりのピクセル）</summary>
    public double PixelsPerTick => _pixelsPerTick;

    /// <summary>曲全体を幅に合わせて表示しているか（拡大・縮小・横スクロールをすると外れ、「全体を表示」で戻る）</summary>
    public bool IsFitToWidth => _isFitToWidth;

    /// <summary>時間軸の欄の幅（行の頭を除いた幅）</summary>
    public double TimelineWidth => _timelineWidth;

    /// <summary>行を並べる欄の高さ（ルーラーとコードトラックを除いた高さ）</summary>
    public double RowsHeight => _rowsHeight;

    /// <summary>見えている時間の長さ（ティック）</summary>
    public double VisibleTicks => _timelineWidth / _pixelsPerTick;

    /// <summary>横スクロールの最大（左端に出せる最も後ろのティック）</summary>
    public double MaxScrollTick => Math.Max(0, ContentTicks - VisibleTicks);

    /// <summary>左端のティック（0～<see cref="MaxScrollTick"/>）</summary>
    public double ScrollTick
    {
        get => _scrollTick;
        set
        {
            double clamped = Math.Clamp(value, 0, MaxScrollTick);
            if (clamped != _scrollTick)
            {
                _scrollTick = clamped;
                _isFitToWidth = false;
                Raise();
            }
        }
    }

    /// <summary>行を並べた全体の高さ</summary>
    public double ContentHeight => Rows.Count * RowHeight;

    /// <summary>縦スクロールの最大</summary>
    public double MaxTopOffset => Math.Max(0, ContentHeight - _rowsHeight);

    /// <summary>縦スクロールの量（ピクセル。0～<see cref="MaxTopOffset"/>）</summary>
    public double TopOffset
    {
        get => _topOffset;
        set
        {
            double clamped = Math.Clamp(value, 0, MaxTopOffset);
            if (clamped != _topOffset)
            {
                _topOffset = clamped;
                Raise();
            }
        }
    }

    /// <summary>コードトラックの帯が始まる高さ（ルーラーとマーカーの帯の下）</summary>
    public static double ChordLaneTop => RulerHeight + MarkerLaneHeight;

    /// <summary>行の欄が始まる高さ（ルーラー・マーカーの帯・コードトラックの下）</summary>
    public static double RowsTop => ChordLaneTop + ChordLaneHeight;

    /// <summary>部品全体の大きさから、どの欄かを決める（座標は部品の左上が原点）。</summary>
    public static ArrangeArea AreaAt(double x, double y, double width, double height)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || width <= HeaderWidth || height <= RowsTop)
        {
            return ArrangeArea.None;
        }

        bool inTimeline = x >= HeaderWidth;
        if (y < RulerHeight)
        {
            return inTimeline ? ArrangeArea.Ruler : ArrangeArea.None;
        }

        if (y < ChordLaneTop)
        {
            return inTimeline ? ArrangeArea.MarkerLane : ArrangeArea.None;
        }

        if (y < RowsTop)
        {
            return inTimeline ? ArrangeArea.ChordLane : ArrangeArea.None;
        }

        return inTimeline ? ArrangeArea.Timeline : ArrangeArea.Header;
    }

    /// <summary>
    /// 部品の 1 点が何に当たったかを調べる（座標は部品の左上が原点）。行の欄で行のない所は <see cref="ArrangeArea.None"/>。
    /// </summary>
    public ArrangeHit HitTest(double x, double y, double width, double height)
    {
        ArrangeArea area = AreaAt(x, y, width, height);
        if (area is not (ArrangeArea.Header or ArrangeArea.Timeline))
        {
            return new ArrangeHit(area, -1, null);
        }

        int row = RowAt(y - RowsTop);
        if (row < 0)
        {
            return new ArrangeHit(ArrangeArea.None, -1, null);
        }

        ArrangeRegion? region = area == ArrangeArea.Timeline ? RegionAt(row, x - HeaderWidth) : null;
        return new ArrangeHit(area, row, region);
    }

    /// <summary>
    /// マウスのホイール（トラックパッドの横の動きも）。Ctrl（Mac は ⌘）で横の拡大・縮小、Shift か横の動きで時間の方向、
    /// それ以外は行の方向にスクロールする。量はノッチ単位（WPF は Delta÷120）。何かしたら true。
    /// </summary>
    /// <param name="ctrl">Ctrl（Mac は ⌘）を押しているか</param>
    /// <param name="shift">Shift を押しているか</param>
    /// <param name="deltaX">横の量（右へ動かすと負）</param>
    /// <param name="deltaY">縦の量（上へ回すと正）</param>
    /// <param name="x">マウスの位置（時間軸の欄の左端からのピクセル。拡大の中心）</param>
    public bool Wheel(bool ctrl, bool shift, double deltaX, double deltaY, double x)
    {
        if (deltaX == 0 && deltaY == 0)
        {
            return false;
        }

        double main = deltaY != 0 ? deltaY : deltaX;
        if (ctrl)
        {
            ZoomAt(main > 0 ? 1.25 : 0.8, Math.Max(0, x));
        }
        else if (shift || Math.Abs(deltaX) > Math.Abs(deltaY))
        {
            double amount = shift ? main : deltaX;
            ScrollTick -= amount * VisibleTicks / 10;
        }
        else
        {
            TopOffset -= deltaY * RowHeight;
        }

        return true;
    }

    /// <summary>
    /// 部品の大きさを伝える（大きさが変わるたびに呼ぶ）。曲全体を表示中なら幅に合わせ直す。スクロールは範囲内に戻す。
    /// </summary>
    /// <param name="width">部品全体の幅</param>
    /// <param name="height">部品全体の高さ</param>
    public void SetViewSize(double width, double height)
    {
        _timelineWidth = Math.Max(0, width - HeaderWidth);
        _rowsHeight = Math.Max(0, height - RowsTop);
        if (_isFitToWidth)
        {
            ApplyFit();
        }

        _scrollTick = Math.Clamp(_scrollTick, 0, MaxScrollTick);
        _topOffset = Math.Clamp(_topOffset, 0, MaxTopOffset);
        Raise();
    }

    /// <summary>曲全体が幅に収まるように表示する（幅が分からないうちは、分かったときに合わせる）。</summary>
    public void FitToWidth()
    {
        _isFitToWidth = true;
        ApplyFit();
        Raise();
    }

    /// <summary>指定した位置（時間軸の欄の x）を中心に横に拡大・縮小する。曲全体の表示は外れる。</summary>
    /// <param name="factor">倍率（1 より大きいと拡大）</param>
    /// <param name="x">中心にする位置（時間軸の欄の左端からのピクセル）</param>
    public void ZoomAt(double factor, double x)
    {
        double tick = XToTick(x);
        _pixelsPerTick = Math.Clamp(_pixelsPerTick * factor, MinPixelsPerTick, MaxPixelsPerTick);
        _isFitToWidth = false;
        _scrollTick = Math.Clamp(tick - (x / _pixelsPerTick), 0, MaxScrollTick);
        Raise();
    }

    /// <summary>
    /// 再生位置が見えるように横にスクロールする（再生中に呼ぶ）。曲全体を表示中はスクロールしない。スクロールしたら true。
    /// </summary>
    public bool FollowPlayhead(long tick)
    {
        if (_isFitToWidth || _timelineWidth <= 0)
        {
            return false;
        }

        double x = TickToX(tick);
        if (x >= 0 && x <= _timelineWidth)
        {
            return false;
        }

        _scrollTick = Math.Clamp(tick, 0, MaxScrollTick);
        Raise();
        return true;
    }

    /// <summary>ティックを時間軸の欄の x にする。</summary>
    public double TickToX(double tick) => (tick - _scrollTick) * _pixelsPerTick;

    /// <summary>時間軸の欄の x をティックにする。</summary>
    public double XToTick(double x) => _scrollTick + (x / _pixelsPerTick);

    /// <summary>x をティックにして、いちばん近い拍の頭に丸める（0 より前は 0）。ルーラーで再生位置を決めるときに使う。</summary>
    public long SnapToBeat(double x)
    {
        long beat = Math.Max(1, Project.TicksPerBeat);
        double tick = Math.Max(0, XToTick(x));
        return (long)Math.Round(tick / beat, MidpointRounding.AwayFromZero) * beat;
    }

    /// <summary>行の上端（行の欄の上端からのピクセル。スクロール分を引いたもの）。</summary>
    public double RowTop(int index) => (index * RowHeight) - _topOffset;

    /// <summary>行の欄の y にある行の番号（行がなければ -1）。</summary>
    public int RowAt(double y)
    {
        if (y < 0)
        {
            return -1;
        }

        int index = (int)Math.Floor((y + _topOffset) / RowHeight);
        return index < Rows.Count ? index : -1;
    }

    /// <summary>行の、時間軸の欄の x にある帯（なければ null）。</summary>
    public ArrangeRegion? RegionAt(int row, double x)
    {
        if (row < 0 || row >= Rows.Count)
        {
            return null;
        }

        double tick = XToTick(x);
        return Rows[row].Regions.FirstOrDefault(r => r.Contains(tick));
    }

    /// <summary>ルーラーの小節番号を何小節おきに出すか（番号と番号の間を <paramref name="minGap"/> ピクセル以上あける）。</summary>
    public long LabelEvery(double minGap = 30)
    {
        double barWidth = Timeline.TicksPerBar * _pixelsPerTick;
        return Math.Max(1, (long)Math.Ceiling(minGap / barWidth));
    }

    /// <summary>行をクリックした：そのトラックを選ぶ（範囲外は何もしない）。選んだら true。</summary>
    public bool SelectRow(int row)
    {
        if (row < 0 || row >= Rows.Count)
        {
            return false;
        }

        _document.SelectedTrackIndex = row;
        return true;
    }

    /// <summary>データが変わった：行を作り直し、曲全体の表示中なら幅に合わせ直して描き直す。</summary>
    public void Invalidate()
    {
        _rows = null;
        if (_isFitToWidth)
        {
            ApplyFit();
        }

        _scrollTick = Math.Clamp(_scrollTick, 0, MaxScrollTick);
        _topOffset = Math.Clamp(_topOffset, 0, MaxTopOffset);
        Raise();
    }

    private void ApplyFit()
    {
        if (_timelineWidth <= 0)
        {
            return;
        }

        _pixelsPerTick = Math.Clamp(_timelineWidth / ContentTicks, MinPixelsPerTick, MaxPixelsPerTick);
        _scrollTick = 0;
    }

    private void Raise()
    {
        OnPropertyChanged(nameof(IsFitToWidth));
        Invalidated?.Invoke(this, EventArgs.Empty);
    }
}
