using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// タイトル初回の表示とリザルトからの復帰を管理する。
/// 復帰ではシーンを切り替えても演出用Canvasを維持する。
/// </summary>
public sealed class BubbleSceneTransition : MonoBehaviour
{
    private const string TitleScene = "TitleScene";
    private const int OverlayOrder = 1100;

    // 長いフレームの直後に、画面を横切るほど泡が飛ぶのを避ける。
    private static float VisualDelta => Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);

    private static readonly ProfilerMarker PresentMarker = new ProfilerMarker("BubbleTransition.PresentTitle");
    private static readonly ProfilerMarker HoldMarker = new ProfilerMarker("BubbleTransition.Hold");
    private static readonly ProfilerMarker ReleaseMarker = new ProfilerMarker("BubbleTransition.StopEmission");
    private static readonly ProfilerMarker UnloadMarker = new ProfilerMarker("BubbleTransition.UnloadResult");

    private static readonly ProfilerMarker CreateMarker = new ProfilerMarker("BubbleTransition.CreateOverlay");
    private static readonly ProfilerMarker InitMarker = new ProfilerMarker("BubbleTransition.InitializeEffect");
    private static readonly ProfilerMarker StartMarker = new ProfilerMarker("BubbleTransition.StartReturn");
    private static readonly ProfilerMarker LoadMarker = new ProfilerMarker("BubbleTransition.RequestTitle");

    private CanvasGroup _visibility;
    private static BubbleSceneTransition _active;
    private static bool _hasEnteredTitle;
    private static bool _returnLoadPending;

    // 計測側は終了後に一度だけ読み取る。測定区間内のログ出力や毎フレームの反射を避ける。
    internal static int CoveredFrame { get; private set; }
    internal static int PresentFrame { get; private set; }
    internal static int DrainEndFrame { get; private set; }

    private BubbleTransitionSettings _settings;
    private BubbleCurtainEffect _effect;
    private Canvas _canvas;
    private GraphicRaycaster _raycaster;
    private AsyncOperation _loading;
    private CancellationTokenSource _lifetime;
    private TitleBubblePopController _pop;
    private AudioSource _titleBgm;
    private float _titleVolume;
    private TitleManager _title;
    private bool _focused;
    private int _focusFrame = -1;

    public static bool IsRunning => _active != null || _returnLoadPending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        _active = null;
        _hasEnteredTitle = false;
        _returnLoadPending = false;
    }

    public static void EnterTitle(
        TitleManager title, BubbleTransitionSettings settings,
        TitleBubblePopController pop, AudioSource bgm)
    {
        if (_active != null)
        {
            _active.AttachTitle(title, pop, bgm);
            return;
        }

        // 復帰の途中で幕が破棄されても、読み込み終了までは初回演出を開始しない。
        if (_returnLoadPending)
        {
            _hasEnteredTitle = true;
            return;
        }

        if (_hasEnteredTitle || !HasValidSettings(settings, title))
        {
            return;
        }

        BubbleSceneTransition transition = TryCreate(settings, title, returning: false);
        if (transition == null)
        {
            return;
        }

        transition.AttachTitle(title, pop, bgm);
        transition.RunAsync(null, null, null).Forget();
    }

    public static bool TryReturnToTitle(
        ResultManager owner, BubbleTransitionSettings settings, AudioSource bgm, Action recover)
    {
        if (owner == null || !owner.isActiveAndEnabled ||
            IsRunning || DiveSceneTransition.IsTransitioning)
        {
            return false;
        }

        if (!HasValidSettings(settings, owner))
        {
            return false;
        }

        if (TitleScenePreloader.Pending || SceneManager.GetSceneByName(TitleScene).isLoaded)
        {
            Debug.LogError("BubbleSceneTransition: TitleSceneが既に読み込まれています。", owner);
            return false;
        }

        if (!Application.CanStreamedLevelBeLoaded(TitleScene))
        {
            Debug.LogError("BubbleSceneTransition: TitleSceneがビルド対象にありません。", owner);
            return false;
        }

        using var marker = StartMarker.Auto();
        BubbleSceneTransition transition = owner.TakePreparedReturn();
        if (transition != null && (!transition.isActiveAndEnabled ||
            transition._settings != settings || transition._visibility == null ||
            transition._canvas == null || transition._raycaster == null || transition._effect == null))
        {
            Destroy(transition.gameObject);
            transition = null;
        }

        if (transition == null)
        {
            transition = PrepareReturn(owner, settings);
        }
        if (transition == null)
        {
            return false;
        }

        // 待機中の解像度変更やレイアウト更新を反映してから、幕の所有権を移す。
        transition._effect.UpdateReturnOrigin(owner.ReturnOrigin);
        transition._focused = Application.isFocused;
        transition._focusFrame = -1;
        DontDestroyOnLoad(transition.gameObject);
        _active = transition;
        transition._visibility.alpha = 1f;
        transition._visibility.blocksRaycasts = true;
        transition._raycaster.enabled = true;
        CoveredFrame = PresentFrame = DrainEndFrame = -1;
        transition.RunAsync(owner, bgm, recover).Forget();
        return true;
    }

    internal static BubbleSceneTransition PrepareReturn(ResultManager owner, BubbleTransitionSettings settings)
    {
        if (owner == null || !owner.isActiveAndEnabled || settings == null || !settings.IsValid())
        {
            return null;
        }

        return TryCreate(settings, owner, returning: true);
    }

    private static bool HasValidSettings(BubbleTransitionSettings settings, Component owner)
    {
        if (settings != null && settings.IsValid())
        {
            return true;
        }

        Debug.LogError("BubbleSceneTransition: 泡の演出設定が未設定、または無効です。", owner);
        return false;
    }

    private static BubbleSceneTransition TryCreate(
        BubbleTransitionSettings settings, Component owner, bool returning)
    {
        using var marker = CreateMarker.Auto();
        var root = new GameObject("BubbleTransition", typeof(RectTransform));
        try
        {
            var transition = root.AddComponent<BubbleSceneTransition>();
            transition._settings = settings;
            transition._focused = Application.isFocused;

            transition._canvas = root.AddComponent<Canvas>();
            transition._canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            transition._canvas.sortingOrder = OverlayOrder;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            transition._raycaster = root.AddComponent<GraphicRaycaster>();

            transition._effect = root.AddComponent<BubbleCurtainEffect>();
            if (returning)
            {
                transition._raycaster.enabled = false;
                transition._visibility = root.AddComponent<CanvasGroup>();
                transition._visibility.alpha = 0f;
                transition._visibility.blocksRaycasts = false;
                transition._effect.Origin = ((ResultManager)owner).ReturnOrigin;
            }
            using (InitMarker.Auto())
            {
                transition._effect.Initialize(settings, returning);
            }
            transition.CreateInputBlocker();

            if (root.scene != owner.gameObject.scene)
            {
                SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
            }

            // 未使用の幕はResultSceneと一緒に破棄し、実行中として扱わない。
            if (!returning)
            {
                _active = transition;
            }
            return transition;
        }
        catch (Exception error)
        {
            root.SetActive(false);
            Destroy(root);
            Debug.LogException(error, owner);
            return null;
        }
    }

    private void CreateInputBlocker()
    {
        var blocker = new GameObject("InputBlocker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = (RectTransform)blocker.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        Image image = blocker.GetComponent<Image>();
        image.raycastTarget = true;
        image.color = Color.clear;
    }

    private void AttachTitle(TitleManager title, TitleBubblePopController pop, AudioSource bgm)
    {
        if (_title != null)
        {
            return;
        }

        _hasEnteredTitle = true;
        _title = title;
        _pop = pop;
        if (_pop != null)
        {
            _pop.IsTransitionInputBlocked = true;
        }

        _titleBgm = bgm;
        if (_titleBgm != null)
        {
            _titleVolume = _titleBgm.volume;
            _titleBgm.volume = 0f;
        }
    }

    private async UniTask RunAsync(ResultManager owner, AudioSource bgm, Action recover)
    {
        using var lifetime = new CancellationTokenSource();
        _lifetime = lifetime;
        CancellationToken token = lifetime.Token;
        bool returning = owner != null;
        float outgoingVolume = bgm != null ? bgm.volume : 0f;
        try
        {
            if (returning)
            {
                Scene source = owner.gameObject.scene;
                await SwitchToTitleAsync(source, bgm, outgoingVolume, token);
                try
                {
                    token.ThrowIfCancellationRequested();
                    using (ReleaseMarker.Auto())
                    {
                        _effect.StopEmission();
                    }
                    await RevealAsync(true, token);
                    DrainEndFrame = Time.frameCount;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    BubbleReturnTrace.Drained();
#endif
                    // 最後の泡が消えたフレームのCanvas更新を先に通す。
                    await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate, token);
                }
                finally
                {
                    // 幕が途中で破棄された場合も、非表示にしたリザルトは解放する。
                    if (source.isLoaded)
                    {
                        using (UnloadMarker.Auto())
                        {
                            if (SceneManager.UnloadSceneAsync(source) == null)
                            {
                                Debug.LogError("BubbleSceneTransition: リザルトを解放できません。");
                            }
                        }
                    }
                }
            }
            else
            {
                // 起動直後の重い初期化フレームを演出時間に含めず、全面を覆った状態で描画を迎える。
                await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate, token);
                await RevealAsync(false, token);
            }

            // 離したフレームの入力まで遮断してからタイトルに渡す。
            do
            {
                await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate, token);
            } while (!_focused || Time.frameCount == _focusFrame || HasUiInput());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 初回タイトルのシーン終了、または演出オブジェクトの破棄。
        }
        catch (Exception error)
        {
            Debug.LogException(error, this);
            if (owner != null && owner.isActiveAndEnabled &&
                owner.gameObject.scene == SceneManager.GetActiveScene())
            {
                if (bgm != null)
                {
                    bgm.volume = outgoingVolume;
                }

                recover?.Invoke();
            }
        }
        finally
        {
            _lifetime = null;
            if (this != null)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
        }
    }

    private async UniTask SwitchToTitleAsync(
        Scene source, AudioSource bgm, float volume, CancellationToken token)
    {
        // Single は未使用アセットの一括解放も行うため、復帰では読み込みと破棄を分ける。
        UnityEngine.ThreadPriority previousPriority = Application.backgroundLoadingPriority;
        var suspendedServices = new List<Behaviour>();
        bool switched = false;
        _returnLoadPending = true;
        try
        {
            Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Low;
            using (LoadMarker.Auto())
            {
                _loading = TitleScenePreloader.Begin();
            }
            if (_loading == null)
            {
                throw new InvalidOperationException("TitleSceneを読み込めません。");
            }

            try
            {
                await CoverAsync(bgm, volume, token);
                CoveredFrame = Time.frameCount;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                BubbleReturnTrace.Covered();
#endif

                // 完全遮蔽を描画するフレームを確保する。
                await NextVisualFrame(token);
                AdvanceCoveredFrame(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // ロードは中断できない。幕が破棄された場合もシーン切り替えは完了させる。
            }

            // 準備完了まではリザルトのカメラと入力システムを維持する。
            while (!_loading.isDone ||
                (!token.IsCancellationRequested && !_effect.HasCoveredMesh))
            {
                await NextVisualFrame(CancellationToken.None);
                AdvanceCoveredFrame(token);
            }

#if UNITY_EDITOR
            // 実機の処理をブロックせずに、長い読み込み待ちだけを再現する。
            double deadline = token.IsCancellationRequested ? 0d :
                Time.realtimeSinceStartupAsDouble + _settings.EditorHoldSeconds;
            while (!token.IsCancellationRequested && Time.realtimeSinceStartupAsDouble < deadline)
            {
                await NextVisualFrame(CancellationToken.None);
                AdvanceCoveredFrame(token);
            }
#endif

            _loading = null;
            Scene title = SceneManager.GetSceneByName(TitleScene);
            TitleManager prepared = TitleScenePreloader.Prepared;
            if (!title.isLoaded || prepared == null || !prepared.isActiveAndEnabled ||
                prepared.gameObject.scene != title)
            {
                throw new InvalidOperationException("TitleSceneの事前準備に失敗しました。");
            }
            while (!prepared.didStart || prepared.IsMusicLoading)
            {
                await NextVisualFrame(CancellationToken.None);
                AdvanceCoveredFrame(token);
                if (prepared == null || !prepared.isActiveAndEnabled)
                {
                    throw new InvalidOperationException("TitleManagerが停止しました。");
                }
            }

            PresentFrame = Time.frameCount;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BubbleReturnTrace.Present();
#endif
            SuspendSourceInputAndAudio(source, suspendedServices);
            using (PresentMarker.Auto())
            {
                prepared.Present();
            }
            if (!HasDisplayCamera(title))
            {
                throw new InvalidOperationException("タイトルカメラが無効です。");
            }
            if (!SceneManager.SetActiveScene(title))
            {
                throw new InvalidOperationException("TitleSceneを有効なシーンに変更できません。");
            }

            // タイトルのカメラが有効になった後にのみ、旧カメラを停止する。
            switched = true;
            if (source.isLoaded)
            {
                foreach (GameObject root in source.GetRootGameObjects())
                {
                    // 同時に存在する旧シーンのUIと背景をタイトルのカメラに映さない。
                    root.SetActive(false);
                }
            }

            // このフレームは完全遮蔽のまま描画する。新規発生は直ちに止める。
        }
        finally
        {
            // 異常終了でもUnityの非同期処理キューとグローバル設定を元に戻す。
            try
            {
                if (_loading != null)
                {
                    while (!_loading.isDone)
                    {
                        await NextVisualFrame(CancellationToken.None);
                        AdvanceCoveredFrame(token);
                    }
                    _loading = null;
                }

                if (!switched)
                {
                    Scene title = SceneManager.GetSceneByName(TitleScene);
                    if (source.isLoaded && title.isLoaded)
                    {
                        AsyncOperation rollback = SceneManager.UnloadSceneAsync(title);
                        if (rollback != null)
                        {
                            while (!rollback.isDone)
                            {
                                await NextVisualFrame(CancellationToken.None);
                                AdvanceCoveredFrame(token);
                            }
                        }
                    }

                    foreach (Behaviour service in suspendedServices)
                    {
                        if (service != null)
                        {
                            service.enabled = true;
                        }
                    }
                }
            }
            finally
            {
                TitleScenePreloader.Finish();
                Application.backgroundLoadingPriority = previousPriority;
                _returnLoadPending = false;
            }
        }
    }

    private void AdvanceCoveredFrame(CancellationToken token)
    {
        if (!token.IsCancellationRequested && _effect != null)
        {
            using (HoldMarker.Auto())
            {
                _effect.Advance(VisualDelta, 1f, 0f);
            }
        }
    }

    private static bool HasDisplayCamera(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Camera camera in root.GetComponentsInChildren<Camera>())
            {
                if (camera.isActiveAndEnabled &&
                    camera.targetDisplay == 0 &&
                    camera.targetTexture == null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void SuspendSourceInputAndAudio(Scene source, List<Behaviour> suspended)
    {
        if (!source.isLoaded)
        {
            return;
        }

        foreach (GameObject root in source.GetRootGameObjects())
        {
            Suspend(root.GetComponentsInChildren<AudioListener>(), suspended);
            Suspend(root.GetComponentsInChildren<BaseInputModule>(), suspended);
            Suspend(root.GetComponentsInChildren<EventSystem>(), suspended);
        }
    }

    private static void Suspend<T>(T[] services, List<Behaviour> suspended) where T : Behaviour
    {
        foreach (T service in services)
        {
            if (service.isActiveAndEnabled)
            {
                suspended.Add(service);
                service.enabled = false;
            }
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // 比較テストB専用。通常と同じ更新順序で描画し、ロードや音量変更を行わない。
    internal async UniTask TraceEffectAsync()
    {
        CancellationToken token = destroyCancellationToken;
        _visibility.alpha = 1f;
        try
        {
            await CoverAsync(null, 0f, token);
            BubbleReturnTrace.Covered();
            await NextVisualFrame(token);
            AdvanceCoveredFrame(token);
            BubbleReturnTrace.Present();
            _effect.StopEmission();
            await RevealAsync(true, token);
            BubbleReturnTrace.Drained();
        }
        finally
        {
            if (_visibility != null) _visibility.alpha = 0f;
        }
    }
#endif

    private async UniTask CoverAsync(AudioSource bgm, float volume, CancellationToken token)
    {
        float elapsed = 0f;
        do
        {
            await NextVisualFrame(token);
            float deltaTime = VisualDelta;
            elapsed += deltaTime;
            float cover = elapsed + 0.000001f >= _settings.CoverSeconds ?
                1f : elapsed / _settings.CoverSeconds;
            _effect.Advance(deltaTime, cover, 0f);
            if (bgm != null)
            {
                bgm.volume = volume * (1f - Mathf.SmoothStep(0f, 1f, cover));
            }
        } while (elapsed + 0.000001f < _settings.CoverSeconds);
    }

    private async UniTask RevealAsync(bool returning, CancellationToken token)
    {
        float duration = returning
            ? _settings.RevealSeconds + _settings.ReturnTailSeconds
            : _settings.IntroSeconds;
        float elapsed = 0f;

        do
        {
            await NextVisualFrame(token);
            float deltaTime = VisualDelta;
            elapsed += deltaTime;
            // 終端に丸めた値を別の浮動小数点式と比較し続けない。
            // 見た目の補間だけを各描画層でクランプする。
            _effect.Advance(deltaTime, 1f, elapsed);
            if (_titleBgm != null)
            {
                _titleBgm.volume = _titleVolume * Mathf.SmoothStep(0f, 1f, elapsed / duration);
            }
        } while (returning ? !_effect.IsEmpty : elapsed < duration);
    }

    private static UniTask NextVisualFrame(CancellationToken token) =>
        UniTask.NextFrame(PlayerLoopTiming.PreLateUpdate, token);

    private static bool HasUiInput()
    {
        var module = EventSystem.current?.currentInputModule as InputSystemUIInputModule;
        InputAction submit = module != null ? module.submit?.action : null;
        var mouse = Mouse.current;
        var touch = Touchscreen.current;
        return (mouse != null && (mouse.leftButton.isPressed ||
                mouse.leftButton.wasPressedThisFrame || mouse.leftButton.wasReleasedThisFrame)) ||
            (touch != null && (touch.primaryTouch.press.isPressed ||
                touch.primaryTouch.press.wasPressedThisFrame || touch.primaryTouch.press.wasReleasedThisFrame)) ||
            (submit != null && (submit.IsPressed() ||
                submit.WasPressedThisFrame() || submit.WasReleasedThisFrame()));
    }

    private void OnApplicationFocus(bool focused)
    {
        _focused = focused;
        _focusFrame = Time.frameCount;
    }

    private void OnDisable()
    {
        _lifetime?.Cancel();
        if (_canvas != null)
        {
            _canvas.enabled = false;
        }

        if (_raycaster != null)
        {
            _raycaster.enabled = false;
        }

        // 復帰の非同期処理はキャンセル後も読み込み・シーン破棄まで完了する。
        if (_active != this)
        {
            return;
        }

        if (_pop != null)
        {
            _pop.IsTransitionInputBlocked = false;
        }

        if (_titleBgm != null)
        {
            _titleBgm.volume = _titleVolume;
        }

        _active = null;
    }
}
