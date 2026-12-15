namespace MusicSoftware.Core.ViewModels;

/// <summary>
/// ステータスバーの「MIDI の信号が来たら光る印」へ知らせる回数を間引く（詳細設計書 2.27）。
/// MIDI のスレッドから <see cref="Pulse"/> を何回呼んでも、UI へ知らせるのは <see cref="NotifyIntervalMs"/> に1回だけにする。
/// 画面は知らせを受けたら印を光らせ、<see cref="LitMilliseconds"/> の間知らせがなければ消す。
/// </summary>
public sealed class MidiActivityLamp
{
    /// <summary>UI へ知らせる最短の間隔（ミリ秒）</summary>
    public const long NotifyIntervalMs = 100;

    /// <summary>最後の知らせから光らせておく時間（ミリ秒。知らせの間隔より長くして、弾き続けている間は消えないようにする）</summary>
    public const int LitMilliseconds = 150;

    private readonly object _lock = new();
    private long? _lastNotified;

    /// <summary>信号が来たことを記録する（どのスレッドからでもよい）。</summary>
    /// <param name="nowMs">今の時刻（ミリ秒）</param>
    /// <returns>UI に知らせる場合 true（最初の信号か、前の知らせから <see cref="NotifyIntervalMs"/> 以上たった）</returns>
    public bool Pulse(long nowMs)
    {
        lock (_lock)
        {
            if (_lastNotified is long last && nowMs - last < NotifyIntervalMs)
            {
                return false;
            }

            _lastNotified = nowMs;
            return true;
        }
    }
}
