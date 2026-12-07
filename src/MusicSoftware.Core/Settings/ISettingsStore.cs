namespace MusicSoftware.Core.Settings;

/// <summary>
/// 設定の読み書き。区画（section）はモードID または "app"。区画ごとに独立して保存する。
/// </summary>
public interface ISettingsStore
{
    /// <summary>区画の設定を読む。ない・壊れている場合は new T() を返す。</summary>
    T Load<T>(string section) where T : class, new();

    /// <summary>区画の設定を書く（メモリ上。ファイルへは Flush で書き出す）。</summary>
    void Save<T>(string section, T value) where T : class;

    /// <summary>ファイルへ書き出す。</summary>
    void Flush();
}
