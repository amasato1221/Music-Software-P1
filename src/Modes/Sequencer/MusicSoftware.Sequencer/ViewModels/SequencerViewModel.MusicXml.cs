using System.Text;
using MusicSoftware.Core.ViewModels;
using MusicSoftware.Sequencer.Editing;
using MusicSoftware.Sequencer.IO;
using MusicSoftware.Sequencer.Model;

namespace MusicSoftware.Sequencer.ViewModels;

/// <summary>シーケンサーの画面の状態のうち、楽譜の MusicXML の読み込み・書き出し（Issue #192）。</summary>
public sealed partial class SequencerViewModel
{
    private RelayCommand? _importMusicXmlCommand;
    private RelayCommand? _exportMusicXmlCommand;

    /// <summary>MusicXML 読み込み（新しいトラックとして追加）</summary>
    public RelayCommand ImportMusicXmlCommand => _importMusicXmlCommand ??= new RelayCommand(() => ImportMusicXml());

    /// <summary>MusicXML 書き出し（ドラム以外の MIDI トラックをすべて）</summary>
    public RelayCommand ExportMusicXmlCommand => _exportMusicXmlCommand ??= new RelayCommand(() => ExportMusicXml());

    /// <summary>
    /// MusicXML を読み込み、最初のパートを新しいトラックとして末尾に追加する（今の曲は入れ替えない）。
    /// トラックが上限なら読み込まない。読み込んだら true。
    /// </summary>
    public bool ImportMusicXml()
    {
        if (Document.Project.Tracks.Count >= SequencerProject.MaxTracks)
        {
            _context.Status.Report($"トラックは {SequencerProject.MaxTracks} 個までのため、MusicXML を読み込めません。");
            return false;
        }

        string? path = _context.Dialogs.OpenFiles("MusicXML を読み込む", MusicXmlImporter.Filter, false).FirstOrDefault();
        if (path is null)
        {
            return false;
        }

        return TryFile("MusicXML を読み込めませんでした。", path, () =>
        {
            MusicXmlImportResult result;
            using (FileStream stream = File.OpenRead(path))
            {
                result = MusicXmlImporter.Import(stream);
            }

            ApplyMusicXml(result, Path.GetFileName(path));
        });
    }

    /// <summary>
    /// 読み込んだ MusicXML を曲に加える（まとめて1回で元に戻せる）。
    /// 音符も音声クリップもない曲なら、テンポ・拍子・調もファイルに合わせる。コードトラックが空ならコード名を入れる。
    /// 結果の説明を返し、ステータスバーにも出す。
    /// </summary>
    /// <param name="result">読み込み結果</param>
    /// <param name="fileName">ファイル名（説明と元に戻すの名前に使う）</param>
    internal string ApplyMusicXml(MusicXmlImportResult result, string fileName)
    {
        ArgumentNullException.ThrowIfNull(result);
        SequencerProject project = Document.Project;
        bool useSettings = ImportedTrackConverter.IsEmpty(project);
        bool useChords = result.Chords.Count > 0 && project.ChordTrack.Count == 0;
        bool settingsChanged = false;
        using (Document.History.BeginGroup($"MusicXML の読み込み（{fileName}）"))
        {
            if (useSettings)
            {
                if (result.Tempo is double tempo)
                {
                    Tempo = tempo;
                    settingsChanged = true;
                }

                if (result.Time is { } time)
                {
                    Numerator = time.Numerator;
                    Denominator = time.Denominator;
                    settingsChanged = true;
                }

                if (result.Key is { } key)
                {
                    KeyRoot = key.Root;
                    SelectedScale = key.Scale;
                    settingsChanged = true;
                }
            }

            Document.History.Execute(new AddTrackCommand(project, result.Track, project.Tracks.Count));
            if (useChords)
            {
                Document.History.Execute(new SetChordTrackCommand(project, result.Chords, "コードトラックの読み込み"));
            }
        }

        Document.SelectedTrackIndex = project.Tracks.Count - 1;
        string message = DescribeMusicXmlImport(result, fileName, settingsChanged, useChords);
        _context.Status.Report(message);
        return message;
    }

    /// <summary>MusicXML の読み込みの結果の説明。</summary>
    internal static string DescribeMusicXmlImport(MusicXmlImportResult result, string fileName, bool settingsChanged, bool chordsAdded)
    {
        ArgumentNullException.ThrowIfNull(result);
        var text = new StringBuilder($"MusicXML を読み込みました：{fileName}（トラック「{result.Track.Name}」、音符 {result.Track.Notes.Count} 個）。");
        if (settingsChanged)
        {
            text.Append("テンポ・拍子・調をファイルに合わせました。");
        }

        if (chordsAdded)
        {
            text.Append($"コード名 {result.Chords.Count} 個をコードトラックに入れました。");
        }
        else if (result.Chords.Count > 0)
        {
            text.Append("コードトラックに入力があるため、コード名は読み込んでいません。");
        }

        foreach (string note in result.Notes)
        {
            text.Append(note);
        }

        return text.ToString();
    }

    /// <summary>
    /// ドラム以外の MIDI トラックをすべて MusicXML に書き出す。書き出せるトラックがなければ知らせて false。
    /// </summary>
    public bool ExportMusicXml()
    {
        const string Title = "MusicXML に書き出す";
        if (MusicXmlExporter.ExportableTracks(Document.Project).Count == 0)
        {
            _context.Dialogs.ShowError(Title, "書き出せるトラックがありません（ドラムと音声トラックは MusicXML に書き出しません）。");
            return false;
        }

        string? path = _context.Dialogs.SaveFile(Title, MusicXmlExporter.Filter, DefaultFileName(MusicXmlExporter.Extension));
        if (path is null)
        {
            return false;
        }

        MusicXmlExportOptions options = CurrentMusicXmlOptions();
        return TryFile("MusicXML に書き出せませんでした。", path, () =>
        {
            int parts;
            using (FileStream stream = File.Create(path))
            {
                parts = MusicXmlExporter.Export(Document.Project, stream, options);
            }

            string tab = options.TabTrack is { } t ? $"「{t.Name}」に TAB 譜を付けています。" : string.Empty;
            _context.Status.Report($"MusicXML に書き出しました：{Path.GetFileName(path)}（{parts} パート）。{tab}");
        });
    }

    /// <summary>
    /// 今の画面に合わせた書き出しの指定：楽譜欄の「表示の細かさ」で揃え、TAB 譜を表示しているときは選択中のトラックに TAB 譜を付ける。
    /// </summary>
    internal MusicXmlExportOptions CurrentMusicXmlOptions()
    {
        bool showsTab = Display is SequencerDisplay.Tab or SequencerDisplay.ScoreAndTab;
        SequencerTrack? tabTrack = showsTab && Document.SelectedNoteTrack is { IsDrum: false } track ? track : null;
        return new MusicXmlExportOptions(Score.SelectedGrid.Ticks, tabTrack, DocumentName);
    }
}
