using MusicSoftware.Player.Models;

namespace MusicSoftware.Player.Services;

/// <summary>曲のタグ（タイトル・アーティストなど）を読む。</summary>
public interface ITagReader
{
    /// <summary>読み取る。読めない場合は例外（呼び出し側でファイル名を使う）。</summary>
    TrackInfo Read(string path);
}
