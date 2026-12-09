using MusicSoftware.Core.Editing;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>
/// 編集中のソングデータ（メモリ上）と、元に戻す履歴・ファイル名・選択中のトラックをまとめたもの。
/// </summary>
public sealed class SequencerDocument
{
    private int _selectedTrackIndex;
    private bool _settingsDirty;

    /// <summary>新しいプロジェクトで作成する。</summary>
    public SequencerDocument()
    {
        Project = SequencerProject.CreateDefault();
        History.Changed += (_, _) => OnHistoryChanged();
    }

    /// <summary>ソングデータ</summary>
    public SequencerProject Project { get; private set; }

    /// <summary>元に戻す履歴</summary>
    public UndoHistory History { get; } = new();

    /// <summary>保存先（未保存なら null）</summary>
    public string? FilePath { get; private set; }

    /// <summary>保存してから変更されたか</summary>
    public bool IsDirty => _settingsDirty || History.IsDirty;

    /// <summary>選択中のトラックの番号（トラックがなければ -1）</summary>
    public int SelectedTrackIndex
    {
        get => _selectedTrackIndex;
        set
        {
            int index = Project.Tracks.Count == 0 ? -1 : Math.Clamp(value, 0, Project.Tracks.Count - 1);
            if (index != _selectedTrackIndex)
            {
                _selectedTrackIndex = index;
                SelectedTrackChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>選択中のトラック</summary>
    public SequencerTrack? SelectedTrack => _selectedTrackIndex >= 0 && _selectedTrackIndex < Project.Tracks.Count ? Project.Tracks[_selectedTrackIndex] : null;

    /// <summary>選択中のトラックが MIDI トラックならそのトラック（音声トラック・未選択なら null）。ノートを編集する操作はこれを対象にする</summary>
    public SequencerTrack? SelectedNoteTrack => SelectedTrack is { IsAudio: false } track ? track : null;

    /// <summary>データが変わった（編集・元に戻す・設定の変更・読み込み）</summary>
    public event EventHandler? Changed;

    /// <summary>プロジェクトが丸ごと入れ替わった（新規・読み込み）</summary>
    public event EventHandler? ProjectReplaced;

    /// <summary>選択中のトラックが変わった</summary>
    public event EventHandler? SelectedTrackChanged;

    /// <summary>プロジェクトを入れ替える（新規・読み込み）。履歴は消え、未変更の状態になる。</summary>
    public void Load(SequencerProject project, string? path)
    {
        Project = project ?? throw new ArgumentNullException(nameof(project));
        FilePath = path;
        _settingsDirty = false;
        _selectedTrackIndex = project.Tracks.Count == 0 ? -1 : 0;
        History.Clear();
        History.MarkSaved();
        ProjectReplaced?.Invoke(this, EventArgs.Empty);
        SelectedTrackChanged?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>保存した。</summary>
    public void MarkSaved(string path)
    {
        FilePath = path;
        _settingsDirty = false;
        History.MarkSaved();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>元に戻す履歴に残さない変更（テンポ・ミュートなど）をした。</summary>
    public void MarkSettingsChanged()
    {
        _settingsDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnHistoryChanged()
    {
        // トラックの削除や元に戻すで選択位置が範囲外になったら直す
        int count = Project.Tracks.Count;
        int fixedIndex = count == 0 ? -1 : Math.Clamp(_selectedTrackIndex, 0, count - 1);
        if (fixedIndex != _selectedTrackIndex)
        {
            _selectedTrackIndex = fixedIndex;
            SelectedTrackChanged?.Invoke(this, EventArgs.Empty);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
