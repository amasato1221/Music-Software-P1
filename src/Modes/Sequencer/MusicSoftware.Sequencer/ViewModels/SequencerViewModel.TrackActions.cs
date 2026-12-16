using MusicSoftware.Core.Theme;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// トラック1つに対する操作（Issue #168。トラック一覧・チャンネルラック・ミキサーの右クリックメニューから使う）。
/// どれも元に戻せる。
/// </summary>
public sealed partial class SequencerViewModel
{
    /// <summary>複製したトラックの名前に付ける言葉</summary>
    public const string CopySuffix = " のコピー";

    /// <summary>トラックの設定画面（D-06）を開くよう頼まれた（画面側が開く）。</summary>
    public event EventHandler<TrackViewModel>? TrackSettingsRequested;

    /// <summary>
    /// トラックを丸ごと複製してすぐ下に入れ、選ぶ（ノート・音声クリップ・音色・エフェクト・送り・オートメーションごと）。
    /// 名前には「のコピー」を付ける。トラックが上限なら false。
    /// </summary>
    public bool DuplicateTrack(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        SequencerProject project = Document.Project;
        int index = project.Tracks.IndexOf(track.Model);
        if (index < 0)
        {
            return false;
        }

        if (project.Tracks.Count >= SequencerProject.MaxTracks)
        {
            _context.Status.Report($"トラックは {SequencerProject.MaxTracks} 個までです。");
            return false;
        }

        // VST3 の楽器・エフェクトは今の設定ごと写す
        CapturePluginStates();
        SequencerTrack copy = ProjectSerializer.CloneTrack(track.Model);
        copy.Name = track.Model.Name + CopySuffix;

        // 色を選んでいないトラックは、位置がずれて色が変わらないよう元の色を引き継ぐ
        copy.Color ??= Wrap(project.ColorIndexOf(index));
        Document.History.Execute(new AddTrackCommand(project, copy, index + 1));
        Document.SelectedTrackIndex = index + 1;
        return true;
    }

    /// <summary>トラックを上下に動かす（-1 で上へ、1 で下へ）。端を越えるなら false。選択中のトラックは選んだまま。</summary>
    public bool MoveTrack(TrackViewModel track, int offset)
    {
        ArgumentNullException.ThrowIfNull(track);
        int from = Document.Project.Tracks.IndexOf(track.Model);
        return from >= 0 && offset != 0 && MoveTrackTo(track, from + offset);
    }

    /// <summary>
    /// トラックを指定の位置へ動かす（ドラッグでの並べ替え）。位置が範囲外・今と同じなら false。選択中のトラックは選んだまま。
    /// </summary>
    /// <param name="track">動かすトラック</param>
    /// <param name="to">動かした後の位置（0 から）</param>
    public bool MoveTrackTo(TrackViewModel track, int to)
    {
        ArgumentNullException.ThrowIfNull(track);
        List<SequencerTrack> tracks = Document.Project.Tracks;
        int from = tracks.IndexOf(track.Model);
        if (from < 0 || to < 0 || to >= tracks.Count || to == from)
        {
            return false;
        }

        // トラックがあれば選択中のトラックは必ずある（選択の番号は範囲内に丸められる）
        SequencerTrack selected = Document.SelectedTrack!;
        Document.History.Execute(new MoveTrackCommand(Document.Project, track.Model, to));
        Document.SelectedTrackIndex = tracks.IndexOf(selected);
        return true;
    }

    /// <summary>その向きへ動かせるか（端を越えない）。メニューの「上へ移動」「下へ移動」を選べるかに使う。</summary>
    public bool CanMoveTrack(TrackViewModel track, int offset)
    {
        ArgumentNullException.ThrowIfNull(track);
        int from = Document.Project.Tracks.IndexOf(track.Model);
        int to = from + offset;
        return from >= 0 && offset != 0 && to >= 0 && to < Document.Project.Tracks.Count;
    }

    /// <summary>
    /// トラックの色を変える（<see cref="TrackColors"/> の番号。null で「自動（並び順の色）」に戻す）。範囲外の番号・今と同じなら false。
    /// </summary>
    public bool SetTrackColor(TrackViewModel track, int? color)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (color is < 0 || color >= TrackColors.Count || track.Model.Color == color)
        {
            return false;
        }

        SequencerTrack model = track.Model;
        int? before = model.Color;
        model.Color = color;
        Document.History.RecordChange("トラックの色の変更", before, color, v => model.Color = v);
        return true;
    }

    /// <summary>トラックの名前を変える（前後の空白は除く）。空・今と同じなら false。</summary>
    public bool RenameTrack(TrackViewModel track, string? name)
    {
        ArgumentNullException.ThrowIfNull(track);
        string trimmed = name?.Trim() ?? string.Empty;
        SequencerTrack model = track.Model;
        if (trimmed.Length == 0 || trimmed == model.Name)
        {
            return false;
        }

        string before = model.Name;
        model.Name = trimmed;
        Document.History.RecordChange("トラック名の変更", before, trimmed, v => model.Name = v);
        return true;
    }

    /// <summary>トラック一覧でその場の名前の変更を始める（そのトラックを選ぶ。F2・メニューの「名前を変える」）。</summary>
    public void BeginRenameTrack(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        // 名前を変えている途中のほかのトラックはやめる（同時に2つは変えない）
        foreach (TrackViewModel other in Tracks)
        {
            other.CancelRename();
        }

        SelectedTrack = track;
        track.BeginRename();
    }

    /// <summary>その場の名前の変更を決める（Enter・欄から離れたとき）。名前が変わったら true。</summary>
    public bool CommitRenameTrack(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!track.IsRenaming)
        {
            return false;
        }

        string text = track.EditName;
        track.CancelRename();
        return RenameTrack(track, text);
    }

    /// <summary>そのトラックを削除する（最後の1つは消さず、ステータスバーで知らせる）。</summary>
    public bool RemoveTrack(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!Document.Project.Tracks.Contains(track.Model))
        {
            return false;
        }

        if (Document.Project.Tracks.Count <= 1)
        {
            _context.Status.Report("最後の1つのトラックは削除できません。");
            return false;
        }

        Document.History.Execute(new RemoveTrackCommand(Document.Project, track.Model));
        return true;
    }

    /// <summary>トラックを選んで、設定画面（D-06）を開くよう画面に頼む。</summary>
    public void RequestTrackSettings(TrackViewModel track)
    {
        ArgumentNullException.ThrowIfNull(track);
        SelectedTrack = track;
        TrackSettingsRequested?.Invoke(this, track);
    }

    private static int Wrap(int index) => ((index % TrackColors.Count) + TrackColors.Count) % TrackColors.Count;
}
