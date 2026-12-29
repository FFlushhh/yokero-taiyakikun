using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Profiling;

/// <summary>
/// 復帰ボタン押下から表示まで、追加読み込みされたタイトルを非表示に保つ。
/// </summary>
internal static class TitleScenePreloader
{
    private static readonly ProfilerMarker Prepare = new ProfilerMarker("BubbleTransition.PrepareTitle");
    // C（読み込みのみ）とD（通常復帰）に共通する同期呼び出しの範囲。
    private static readonly ProfilerMarker LoadCall = new ProfilerMarker("BubbleTransition.LoadSceneAsync");
    private static AsyncOperation _operation;
    internal static TitleManager Prepared { get; private set; }
    internal static bool Pending => _operation != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        SceneManager.sceneLoaded -= HideWorld;
        _operation = null;
        Prepared = null;
    }

    internal static AsyncOperation Begin()
    {
        SceneManager.sceneLoaded += HideWorld;
        try
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BubbleReturnTrace.Request();
#endif
            using (LoadCall.Auto())
                _operation = SceneManager.LoadSceneAsync("TitleScene", LoadSceneMode.Additive);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BubbleReturnTrace.Observe(_operation);
#endif
            return _operation;
        }
        finally
        {
            if (!Pending)
            {
                Reset();
            }
        }
    }

    internal static void Register(TitleManager title) => Prepared = title;

    private static void HideWorld(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "TitleScene" || mode != LoadSceneMode.Additive)
        {
            return;
        }
        SceneManager.sceneLoaded -= HideWorld;
        using (Prepare.Auto())
        {
            if (Prepared != null)
            {
                Prepared.HideWorld(scene);
            }
        }
    }

    internal static void Finish() => Reset();
}
