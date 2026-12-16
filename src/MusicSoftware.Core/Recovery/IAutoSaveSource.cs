namespace MusicSoftware.Core.Recovery;

/// <summary>
/// 自動保存に対応したモード（またはその一部）。<see cref="Modes.IModeModule"/> と一緒に実装すると、
/// シェルが数分おきに保存していない作業の復元用コピーをアプリのデータフォルダへ書き、
/// 次の起動時に前回の作業を復元できるようにする（詳細設計書 2.22）。
/// 本来のファイルは上書きしない。呼び出しはすべて UI スレッドから行う。
/// </summary>
public interface IAutoSaveSource
{
    /// <summary>自動保存の区別に使う ID（ファイル名に使う。モード ID と同じにする）</summary>
    string AutoSaveId { get; }

    /// <summary>復元の確認画面に出す名前（「シーケンサー」など）</summary>
    string AutoSaveName { get; }

    /// <summary>保存していない変更があるか（false なら復元用コピーを消す）</summary>
    bool HasUnsavedChanges { get; }

    /// <summary>今は書き出せないか（録音中など。true の間は前回のコピーをそのまま残す）</summary>
    bool IsAutoSaveBusy { get; }

    /// <summary>今の作業を書き出す。</summary>
    AutoSaveSnapshot CaptureAutoSave();

    /// <summary>
    /// 復元用コピーの中身を読み込み、保存していない状態として開く。
    /// </summary>
    /// <param name="content">復元用コピーの中身（<see cref="AutoSaveSnapshot.Content"/>）</param>
    /// <param name="originalPath">元のファイルの場所（無題なら null）</param>
    /// <returns>開けたら true</returns>
    bool RestoreAutoSave(string content, string? originalPath);
}

/// <summary>自動保存で書き出した作業の中身。</summary>
/// <param name="Content">保存形式の文字列（シーケンサーは .msproj と同じ JSON）</param>
/// <param name="Extension">復元用コピーの拡張子（".msproj" など）</param>
/// <param name="OriginalPath">元のファイルの場所（無題なら null）</param>
public sealed record AutoSaveSnapshot(string Content, string Extension, string? OriginalPath);
