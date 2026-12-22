using UnityEngine;

/// <summary>
/// TitleScene の管理クラス
/// - BGM の再生
/// - スタート時の効果音再生 → メインシーンへ遷移
/// - アプリ終了（ビルド時のみ有効）
/// </summary>
[DefaultExecutionOrder(-31000)]
public class TitleManager : MonoBehaviour
{
    [Header("Scene Transition")]
    [SerializeField] private DiveSceneTransition _diveTransition;
    [SerializeField] private BubbleTransitionSettings _bubbleTransitionSettings;
    [SerializeField] private TitleBubblePopController _bubblePop;

    [Header("Audio Source")]
    [SerializeField] private AudioSource _bgm;
    [SerializeField] private AudioSource _startSound;

    [Header("Additive title display")]
    [SerializeField] private Camera _displayCamera;
    [SerializeField] private Canvas _displayCanvas;
    [SerializeField] private GameObject _events;
    private readonly System.Collections.Generic.List<Renderer> _hidden = new();
    private bool _prepared;

    // 背景読み込み中の音源を再生開始フレームで同期的に待たない。
    internal bool IsMusicLoading => _bgm != null && _bgm.clip != null &&
        _bgm.clip.loadState == AudioDataLoadState.Loading;

    private void Awake()
    {
        if (TitleScenePreloader.Pending && TitleScenePreloader.Prepared == null)
        {
            _prepared = true;
            TitleScenePreloader.Register(this);
            _bubblePop.IsTransitionInputBlocked = true;
            SetDisplay(false);
            return;
        }
        BubbleSceneTransition.EnterTitle(this, _bubbleTransitionSettings, _bubblePop, _bgm);
    }

    private void Start()
    {
        if (!_prepared)
        {
            PlayMusic();
        }
    }

    private void SetDisplay(bool visible)
    {
        _displayCamera.enabled = visible;
        _displayCamera.GetComponent<AudioListener>().enabled = visible;
        _displayCanvas.enabled = visible;
        _displayCanvas.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled = visible;
        _events.SetActive(visible);
    }

    internal void HideWorld(UnityEngine.SceneManagement.Scene scene)
    {
        // 別シーンのカメラにも描かれるSpriteとParticleを初期化後に隠す。
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Renderer item in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!item.forceRenderingOff)
                {
                    item.forceRenderingOff = true;
                    _hidden.Add(item);
                }
            }
        }
    }

    internal void Present()
    {
        _prepared = false;
        _bubblePop.IsTransitionInputBlocked = false;
        BubbleSceneTransition.EnterTitle(this, _bubbleTransitionSettings, _bubblePop, _bgm);
        foreach (Renderer item in _hidden)
        {
            if (item != null)
            {
                item.forceRenderingOff = false;
            }
        }
        _hidden.Clear();
        SetDisplay(true);
        PlayMusic();
    }

    private void PlayMusic()
    {
        if (_bgm != null)
        {
            _bgm.loop = true;
            _bgm.Play();
        }
    }

    public void StartGame()
    {
        if (_prepared || BubbleSceneTransition.IsRunning)
        {
            return;
        }

        if (_diveTransition == null)
        {
            Debug.LogError(
                "TitleManager: DiveSceneTransitionが未設定です。",
                this);

            return;
        }

        // 共通トランジションの開始に成功した場合のみSEを再生する。
        if (!_diveTransition.TryPlayToMainScene(_bgm))
        {
            return;
        }

        // 既存のボタン操作SEを維持する。
        if (_startSound != null && _startSound.clip != null)
        {
            _startSound.Play();
        }
    }

    /// <summary>
    /// アプリ終了（エディタ上では動作しない）
    /// </summary>
    public void QuitGame()
    {
        if (_prepared || BubbleSceneTransition.IsRunning)
        {
            return;
        }

        Application.Quit();
    }
}
