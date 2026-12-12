using MusicSoftware.Audio.Modes;
using MusicSoftware.AudioEdit;
using MusicSoftware.AudioEdit.Views;
using MusicSoftware.Browser;
using MusicSoftware.Browser.Views;
using MusicSoftware.Core.Assets;
using MusicSoftware.Core.Logging;
using MusicSoftware.Core.Modes;
using MusicSoftware.Player.Views;
using MusicSoftware.Recorder.Views;
using MusicSoftware.Sampler;
using MusicSoftware.Sampler.Views;
using MusicSoftware.Sequencer.Views;
using MusicSoftware.Shared.Wpf.Modes;
using MusicSoftware.Synth.Views;

namespace MusicSoftware.App;

/// <summary>
/// 全モードの登録。モードを増やす・減らすときはこのファイルだけを変更する（共通基盤担当のみ編集）。
/// </summary>
public static class ModeCatalog
{
    /// <summary>
    /// 全モードを作る。あるモードの作成に失敗しても、そのモードを「準備中」にして他のモードは使えるようにする。
    /// </summary>
    public static IReadOnlyList<IModeViewFactory> CreateAll(ModeContext context, IAppLogger logger)
    {
        // 素材ブラウザの読み込み先・素材の知らせ元。全モードを作ったあとに登録する
        var assetRouter = new AssetLoadRouter(context.Navigator);
        // 各モードの「送る ▾」・ドラッグの送り先も同じ一覧を使う（Issue #114）
        context.AudioSend.Router = assetRouter;
        var creators = new (string Id, string Name, int Order, Func<IModeViewFactory> Create)[]
        {
            (ModeIds.Player, "プレイヤー", 10, () => new PlayerModeViewFactory(context)),
            (ModeIds.Synth, "シンセサイザー", 20, () => new SynthModeViewFactory(context)),
            (ModeIds.Sequencer, "シーケンサー", 30, () => new SequencerModeViewFactory(context)),
            (ModeIds.Recorder, "録音・エフェクト", 40, () => new RecorderModeViewFactory(context)),
            (SamplerMode.Id, SamplerMode.DisplayName, SamplerMode.Order, () => new SamplerModeViewFactory(context)),
            (AudioEditMode.Id, AudioEditMode.DisplayName, AudioEditMode.Order, () => new AudioEditModeViewFactory(context)),
            (BrowserMode.Id, BrowserMode.DisplayName, BrowserMode.Order, () => new BrowserModeViewFactory(context, assetRouter)),
        };

        var result = new List<IModeViewFactory>();
        foreach (var (id, name, order, create) in creators)
        {
            try
            {
                result.Add(create());
            }
            catch (Exception ex)
            {
                logger.Error($"モード「{name}」を作成できませんでした", ex);
                result.Add(new PlaceholderModeViewFactory(new PlaceholderModeModule(id, name, "読み込みに失敗しました（ログを確認してください）", order)));
            }
        }

        // 素材ブラウザとつなぐ：IAssetLoadTarget / IAssetProvider を実装しているモードを登録する
        foreach (IModeViewFactory factory in result)
        {
            assetRouter.RegisterModule(factory.Module);
        }

        return result;
    }
}
