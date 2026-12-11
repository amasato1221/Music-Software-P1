using MusicSoftware.AudioEdit;
using MusicSoftware.AudioEdit.Avalonia;
using MusicSoftware.Audio.Modes;
using MusicSoftware.Browser;
using MusicSoftware.Browser.Avalonia;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Recorder.Avalonia;
using MusicSoftware.Player.Avalonia;
using MusicSoftware.Sampler;
using MusicSoftware.Shared.Avalonia.Modes;

namespace MusicSoftware.App.Avalonia;

/// <summary>
/// Avalonia 版の全モードの登録（WPF 版の ModeCatalog と同じ役割）。
/// 各モードの画面（*.Avalonia）ができたら、そのモードの行の「準備中」を画面の作成に置き換える（1 モード 1 行）。
/// </summary>
public static class ModeCatalog
{
    /// <summary>画面がまだないモードの「準備中」の説明</summary>
    public const string PreparingMessage = "Mac 版の画面は準備中です";

    /// <summary>作成に失敗したモードの説明</summary>
    public const string FailedMessage = "読み込みに失敗しました（ログを確認してください）";

    /// <summary>
    /// 全モードを作る。あるモードの作成に失敗しても、そのモードを「準備中」にして他のモードは使えるようにする。
    /// </summary>
    public static IReadOnlyList<IModeViewFactory> CreateAll(ModeContext context, IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(context);

        // 素材ブラウザの読み込み先・素材の知らせ元。全モードを作ったあとに登録する
        var assetRouter = new AssetLoadRouter(context.Navigator);
        // 各モードの「送る ▾」・ドラッグの送り先も同じ一覧を使う（Issue #114）
        context.AudioSend.Router = assetRouter;
        var creators = new ModeCreator[]
        {
            new(ModeIds.Player, "プレイヤー", 10, () => new PlayerModeViewFactory(context)),
            new(ModeIds.Synth, "シンセサイザー", 20, () => new MusicSoftware.Synth.Avalonia.SynthModeViewFactory(context)),
            new(ModeIds.Sequencer, "シーケンサー", 30, () => new MusicSoftware.Sequencer.Avalonia.SequencerModeViewFactory(context)),
            new(ModeIds.Recorder, "録音・エフェクト", 40, () => new RecorderModeViewFactory(context)),
            new(SamplerMode.Id, SamplerMode.DisplayName, SamplerMode.Order, () => new MusicSoftware.Sampler.Avalonia.SamplerModeViewFactory(context)),
            new(AudioEditMode.Id, AudioEditMode.DisplayName, AudioEditMode.Order, () => new AudioEditModeViewFactory(context)),
            new(BrowserMode.Id, BrowserMode.DisplayName, BrowserMode.Order, () => new BrowserModeViewFactory(context, assetRouter)),
        };

        return Create(creators, assetRouter, logger);
    }

    /// <summary>モードを順に作り、失敗したモードは「準備中」にする。そのあと素材ブラウザとつなぐ。</summary>
    internal static IReadOnlyList<IModeViewFactory> Create(IEnumerable<ModeCreator> creators, AssetLoadRouter assetRouter, IAppLogger logger)
    {
        var result = new List<IModeViewFactory>();
        foreach (ModeCreator creator in creators)
        {
            try
            {
                result.Add(creator.Create());
            }
            catch (Exception ex)
            {
                logger.Error($"モード「{creator.Name}」を作成できませんでした", ex);
                result.Add(new PlaceholderModeViewFactory(new PlaceholderModeModule(creator.Id, creator.Name, FailedMessage, creator.Order)));
            }
        }

        // 素材ブラウザとつなぐ：IAssetLoadTarget / IAssetProvider を実装しているモードを登録する
        foreach (IModeViewFactory factory in result)
        {
            assetRouter.RegisterModule(factory.Module);
        }

        return result;
    }

    private static IModeViewFactory Preparing(string id, string name, int order) =>
        new PlaceholderModeViewFactory(new PlaceholderModeModule(id, name, PreparingMessage, order));
}

/// <summary>モード 1 つの作り方。</summary>
/// <param name="Id">モードID</param>
/// <param name="Name">表示名（失敗したときの「準備中」に使う）</param>
/// <param name="Order">並び順</param>
/// <param name="Create">作成</param>
internal sealed record ModeCreator(string Id, string Name, int Order, Func<IModeViewFactory> Create);
