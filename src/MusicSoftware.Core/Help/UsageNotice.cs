namespace MusicSoftware.Core.Help;

/// <summary>
/// 「ヘルプ → 利用上の注意」に載せる注意書き1件。
/// 初回の同意のあとは各画面に出さず、ここからいつでも読めるようにする（本人の決定 2026-12-09）。
/// </summary>
/// <param name="Title">見出し（機能の名前）</param>
/// <param name="Body">本文</param>
public sealed record UsageNotice(string Title, string Body);
