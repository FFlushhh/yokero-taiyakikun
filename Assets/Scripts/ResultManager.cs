using System;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// リザルト画面の背景、ランキング、表示演出および
/// ボタン操作を管理する。
/// ランキング圏外の場合は表示演出のスキップを許可し、
/// 演出終了直後の誤操作とシーン遷移の多重実行を防止する。
/// </summary>
public sealed class ResultManager : MonoBehaviour
{
    private const int RankingCount = 5;
    private const int NoRankIndex = -1;

    private const float HighlightSpeed = 4f;
    private const float HighlightMinAlpha = 0.5f;

    private enum PresentationState
    {
        WaitingForEntrance,
        Presenting,
        WaitingForInputRelease,
        Ready,
        Transitioning,
        Stopped
    }

    [Header("UI References")]
    [SerializeField] private GameObject _survivalTimePanel;
    [SerializeField] private GameObject _rankingPanel;

    [FormerlySerializedAs("survivalTimeText")]
    [SerializeField] private TMP_Text _survivalTimeText;

    [FormerlySerializedAs("rankingText")]
    [SerializeField] private TMP_Text _rankingText;

    [FormerlySerializedAs("retryButton")]
    [SerializeField] private Button _retryButton;

    [FormerlySerializedAs("backToTitleButton")]
    [SerializeField] private Button _backToTitleButton;

    [SerializeField] private Image _inputBlocker;

    [Header("Scene Transition")]
    [SerializeField] private DiveSceneTransition _diveTransition;
    [SerializeField] private BubbleTransitionSettings _bubbleTransitionSettings;

    [Header("Sequence Timing (seconds)")]
    [FormerlySerializedAs("showRankingDelay")]
    [SerializeField, Min(0f)]
    private float _showRankingDelay = 1.5f;

    [FormerlySerializedAs("showButtonsDelay")]
    [SerializeField, Min(0f)]
    private float _showButtonsDelay = 1f;

    [FormerlySerializedAs("highlightDuration")]
    [SerializeField, Min(0f)]
    private float _highlightDuration = 0.8f;

    [SerializeField, Min(0f)]
    private float _inputQuietDuration = 0.25f;

    [Header("Result Background")]
    [SerializeField] private GameObject _gameOverBackgroundRoot;
    [SerializeField] private GameObject _gameClearBackgroundRoot;

    [SerializeField, Min(0f)]
    private float _gameClearTime = GameManager.GameClearTime;

    [Header("Audio Sources")]
    [SerializeField] private AudioSource _bgm;

    private const string RankingEntryClipPath = "RankingEntry";
    [SerializeField] private AudioSource _rankingEntrySource;
    private AudioClip _rankingEntryClip;

#if UNITY_EDITOR
    // 音声デバイスに依存せず、実際の再生要求をテストで観測する。
    internal Action<AudioSource, AudioClip> RankingEntryRequested;
#endif

    private readonly int[] _ranks = new int[RankingCount];

    private PresentationState _state =
        PresentationState.WaitingForEntrance;

    private CancellationTokenSource _presentationCts;

    private int _lastTime;
    private int _newRankIndex = NoRankIndex;

    private bool _isSkipRequested;
    private bool _hasApplicationFocus;

    private int _presentationStartFrame;
    private double _lastInputTime;

    // スキップ・解放待ちを含む既存の状態遷移は変更しない。
    public bool CanPlayBackgroundFeedback => isActiveAndEnabled && _hasApplicationFocus &&
        _state == PresentationState.Ready && !BubbleSceneTransition.IsRunning &&
        !DiveSceneTransition.IsTransitioning;

    private bool CanSkip => _newRankIndex == NoRankIndex;

    private void Awake()
    {
        _hasApplicationFocus = Application.isFocused;

        _lastTime = PlayerPrefs.GetInt(ScoreKeys.LastTime);

        UpdateResultBackground();

        if (!ValidatePresentationReferences())
        {
            _state = PresentationState.Stopped;
            enabled = false;
            return;
        }

        InitializePresentationUI();

        LoadRanking();
        UpdateRanking();

        // 公開リポジトリには素材を含めない。表示フレームでの読み込みも避ける。
        if (_newRankIndex != NoRankIndex)
        {
            _rankingEntryClip = Resources.Load<AudioClip>(RankingEntryClipPath);
        }
    }

    internal BubbleSceneTransition PreparedReturn { get; private set; }

    internal BubbleSceneTransition TakePreparedReturn()
    {
        BubbleSceneTransition prepared = PreparedReturn;
        PreparedReturn = null;
        return prepared;
    }

    internal Vector2 ReturnOrigin
    {
        get
        {
            RectTransform rect = (RectTransform)_backToTitleButton.transform;
            Canvas canvas = _backToTitleButton.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            return new Vector2(Mathf.Clamp01(point.x / Mathf.Max(1, Screen.width)),
                Mathf.Clamp01(point.y / Mathf.Max(1, Screen.height)));
        }
    }

    private void OnDisable()
    {
        _state = PresentationState.Stopped;
        if (_rankingEntrySource != null && _rankingEntrySource != _bgm &&
            _rankingEntrySource.isActiveAndEnabled)
        {
            _rankingEntrySource.Stop();
        }

        BubbleSceneTransition prepared = TakePreparedReturn();
        if (prepared != null)
        {
            Destroy(prepared.gameObject);
        }

        CancelPresentation();

        // 無効化中に外部からボタン操作されないようにする。
        SetInputLocked(true);

        if (_rankingText != null)
        {
            _rankingText.alpha = 1f;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        _hasApplicationFocus = hasFocus;
        _lastInputTime = Time.unscaledTimeAsDouble;

        if (_state != PresentationState.Ready)
        {
            return;
        }

        // フォーカス復帰時のクリックが
        // ボタン操作として処理されることを防ぐ。
        _state = PresentationState.WaitingForInputRelease;

        SetInputLocked(true);
        StartInputReleaseWait();
    }

    /// <summary>
    /// シーン遷移演出の完了後にリザルトの表示を開始する。
    /// </summary>
    public void BeginResultPresentation()
    {
        if (!isActiveAndEnabled ||
            _state != PresentationState.WaitingForEntrance)
        {
            return;
        }

        _state = PresentationState.Presenting;
        _isSkipRequested = false;
        _presentationStartFrame = Time.frameCount;

        _survivalTimePanel.SetActive(true);

        if (_bgm != null)
        {
            _bgm.loop = true;
            _bgm.Play();
        }

        CancellationToken cancellationToken =
            CreatePresentationToken();

        ShowResultSequenceAsync(cancellationToken).Forget();
    }

    private bool ValidatePresentationReferences()
    {
        if (_survivalTimePanel != null &&
            _rankingPanel != null &&
            _survivalTimeText != null &&
            _rankingText != null &&
            _retryButton != null &&
            _backToTitleButton != null &&
            _inputBlocker != null)
        {
            return true;
        }

        Debug.LogError(
            "ResultManager: リザルトUIの参照が未設定です。",
            this);

        return false;
    }

    private void InitializePresentationUI()
    {
        _survivalTimeText.text =
            $"{SurvivalRecord.Format(_lastTime)}秒";

        _rankingText.alpha = 1f;

        _survivalTimePanel.SetActive(false);
        _rankingPanel.SetActive(false);
        _retryButton.gameObject.SetActive(false);
        _backToTitleButton.gameObject.SetActive(false);

        // 透明なImageを使用して演出中のUI入力を遮断する。
        _inputBlocker.color = Color.clear;
        _inputBlocker.raycastTarget = true;
        _inputBlocker.alphaHitTestMinimumThreshold = 0f;

        SetInputLocked(true);
    }

    private CancellationToken CreatePresentationToken()
    {
        CancelPresentation();

        _presentationCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                destroyCancellationToken);

        return _presentationCts.Token;
    }

    private void CancelPresentation()
    {
        if (_presentationCts == null)
        {
            return;
        }

        _presentationCts.Cancel();
        _presentationCts.Dispose();
        _presentationCts = null;
    }

    /// <summary>
    /// 生存時間、ランキング、新記録演出、ボタンを順に表示する。
    /// </summary>
    private async UniTask ShowResultSequenceAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await WaitForPresentationDelayAsync(
                _showRankingDelay,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            UpdateRankingDisplay();
            _rankingPanel.SetActive(true);

            if (!CanSkip)
            {
                // 金色の行を表示したフレームで一度だけ鳴らす。
                cancellationToken.ThrowIfCancellationRequested();
                PlayRankingEntrySound();
                await HighlightNewRecordAsync(
                    cancellationToken);
            }

            await WaitForPresentationDelayAsync(
                _showButtonsDelay,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            ShowResultButtons();

            await WaitForInputReleaseAsync(cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // 無効化または破棄による正常な処理終了
        }
    }

    private void PlayRankingEntrySound()
    {
        if (!isActiveAndEnabled || _rankingEntrySource == null ||
            _rankingEntrySource == _bgm || !_rankingEntrySource.isActiveAndEnabled ||
            _rankingEntryClip == null || _rankingEntryClip.loadState == AudioDataLoadState.Failed)
        {
            return;
        }

        _rankingEntrySource.PlayOneShot(_rankingEntryClip);
#if UNITY_EDITOR
        RankingEntryRequested?.Invoke(_rankingEntrySource, _rankingEntryClip);
#endif
    }

    /// <summary>
    /// 非スケール時間で表示間隔を待機する。
    /// スキップ要求を受け付けた場合は残りの待機を省略する。
    /// </summary>
    private async UniTask WaitForPresentationDelayAsync(
        float duration,
        CancellationToken cancellationToken)
    {
        double endTime =
            Time.unscaledTimeAsDouble +
            Mathf.Max(0f, duration);

        while (!_isSkipRequested &&
               Time.unscaledTimeAsDouble < endTime)
        {
            // uGUIの入力処理後に状態を更新し、
            // 同一フレーム内のクリックの持ち越しを防ぐ。
            await UniTask.NextFrame(
                PlayerLoopTiming.LastPostLateUpdate,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            if (CanSkip &&
                _hasApplicationFocus &&
                Time.frameCount != _presentationStartFrame &&
                Mouse.current != null &&
                Mouse.current.leftButton.wasPressedThisFrame)
            {
                _isSkipRequested = true;
            }
        }
    }

    private void ShowResultButtons()
    {
        SetInputLocked(true);

        _retryButton.gameObject.SetActive(true);
        _backToTitleButton.gameObject.SetActive(true);

        // 入力解放待ちの間に通常のCanvas更新を通す。タイトルの読み込みは押下まで行わない。
        if (PreparedReturn == null)
        {
            PreparedReturn = BubbleSceneTransition.PrepareReturn(this, _bubbleTransitionSettings);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BubbleReturnTrace.Prepare();
#endif
        }

        _state = PresentationState.WaitingForInputRelease;
        _lastInputTime = Time.unscaledTimeAsDouble;
    }

    private void StartInputReleaseWait()
    {
        CancellationToken cancellationToken =
            CreatePresentationToken();

        RestoreInputAsync(cancellationToken).Forget();
    }

    private async UniTask RestoreInputAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await WaitForInputReleaseAsync(cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // 無効化または破棄による正常な処理終了
        }
    }

    /// <summary>
    /// マウスボタンが解放され、一定時間入力されていない
    /// ことを確認してからボタン操作を許可する。
    /// </summary>
    private async UniTask WaitForInputReleaseAsync(
        CancellationToken cancellationToken)
    {
        _lastInputTime = Time.unscaledTimeAsDouble;

        while (true)
        {
            await UniTask.NextFrame(
                PlayerLoopTiming.LastPostLateUpdate,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            double currentTime = Time.unscaledTimeAsDouble;

            if (!_hasApplicationFocus ||
                Mouse.current == null)
            {
                _lastInputTime = currentTime;
                continue;
            }

            Mouse mouse = Mouse.current;

            bool hasInput =
                mouse.leftButton.isPressed ||
                mouse.leftButton.wasPressedThisFrame ||
                mouse.leftButton.wasReleasedThisFrame;

            if (hasInput)
            {
                _lastInputTime = currentTime;
                continue;
            }

            double quietDuration =
                currentTime - _lastInputTime;

            if (quietDuration <
                Mathf.Max(0f, _inputQuietDuration))
            {
                continue;
            }

            _state = PresentationState.Ready;
            SetInputLocked(false);

            return;
        }
    }

    private void SetInputLocked(bool isLocked)
    {
        if (_retryButton != null)
        {
            _retryButton.interactable = !isLocked;
        }

        if (_backToTitleButton != null)
        {
            _backToTitleButton.interactable = !isLocked;
        }

        if (_inputBlocker != null)
        {
            _inputBlocker.gameObject.SetActive(isLocked);
        }
    }

    /// <summary>
    /// 生存時間に応じてリザルト背景を切り替える。
    /// </summary>
    private void UpdateResultBackground()
    {
        if (_gameOverBackgroundRoot == null ||
            _gameClearBackgroundRoot == null)
        {
            Debug.LogError(
                "ResultManager: 背景オブジェクトが未設定です。",
                this);

            return;
        }

        if (_gameOverBackgroundRoot ==
            _gameClearBackgroundRoot)
        {
            Debug.LogError(
                "ResultManager: 同一の背景オブジェクトが設定されています。",
                this);

            return;
        }

        bool isGameClear = _lastTime >= SurvivalRecord.ToCentiseconds(_gameClearTime);

        // 非表示側を先に無効化し、背景の同時表示を防ぐ。
        if (isGameClear)
        {
            _gameOverBackgroundRoot.SetActive(false);
            _gameClearBackgroundRoot.SetActive(true);
        }
        else
        {
            _gameClearBackgroundRoot.SetActive(false);
            _gameOverBackgroundRoot.SetActive(true);
        }
    }

    private void LoadRanking()
    {
        for (int i = 0; i < RankingCount; i++)
        {
            _ranks[i] = PlayerPrefs.GetInt(
                $"{ScoreKeys.RankingPrefix}{i + 1}");
        }
    }

    /// <summary>
    /// 今回の生存時間をランキングに反映して保存する。
    /// </summary>
    private void UpdateRanking()
    {
        _newRankIndex = NoRankIndex;

        for (int i = 0; i < RankingCount; i++)
        {
            if (_lastTime <= _ranks[i])
            {
                continue;
            }

            // 下位の記録から移動し、
            // 未処理の記録の上書きを防ぐ。
            for (int j = RankingCount - 1; j > i; j--)
            {
                _ranks[j] = _ranks[j - 1];
            }

            _ranks[i] = _lastTime;
            _newRankIndex = i;

            break;
        }

        for (int i = 0; i < RankingCount; i++)
        {
            PlayerPrefs.SetInt(
                $"{ScoreKeys.RankingPrefix}{i + 1}",
                _ranks[i]);
        }

        PlayerPrefs.Save();
    }

    private void UpdateRankingDisplay()
    {
        StringBuilder builder = new StringBuilder(256);

        for (int i = 0; i < RankingCount; i++)
        {
            bool isNewRank = i == _newRankIndex;

            if (isNewRank)
            {
                builder.Append("<color=#FFD700>");
            }

            builder.Append($"<mspace=0.72em>{i + 1}</mspace>: ");
            if (_ranks[i] == 0)
                builder.Append("<mspace=0.72em>     ー</mspace>");
            else
                builder.Append($"<mspace=0.72em>{SurvivalRecord.Format(_ranks[i]),6}</mspace>秒");

            if (isNewRank)
            {
                builder.Append(" <size=50%>ランクイン！</size></color>");
            }

            if (i < RankingCount - 1)
            {
                builder.Append('\n');
            }
        }

        // TMP_Textへの代入を1回にまとめる。
        _rankingText.text = builder.ToString();
    }

    /// <summary>
    /// ランキング入りした場合のハイライト演出を実行する。
    /// </summary>
    private async UniTask HighlightNewRecordAsync(
        CancellationToken cancellationToken)
    {
        double startTime = Time.unscaledTimeAsDouble;
        float duration = Mathf.Max(0f, _highlightDuration);

        while (Time.unscaledTimeAsDouble - startTime < duration)
        {
            float elapsedTime =
                (float)(Time.unscaledTimeAsDouble - startTime);

            float progress = Mathf.PingPong(
                elapsedTime * HighlightSpeed,
                1f);

            _rankingText.alpha = Mathf.Lerp(
                HighlightMinAlpha,
                1f,
                progress);

            await UniTask.NextFrame(
                PlayerLoopTiming.LastPostLateUpdate,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
        }

        _rankingText.alpha = 1f;
    }

    /// <summary>
    /// デバッグ用のランキング初期化
    /// </summary>
    [ContextMenu("Clear Ranking")]
    public void ClearRanking()
    {
        for (int i = 0; i < RankingCount; i++)
        {
            PlayerPrefs.DeleteKey(
                $"{ScoreKeys.RankingPrefix}{i + 1}");
        }

        PlayerPrefs.Save();

        Debug.Log("ランキングをリセットしました。", this);
    }

    /// <summary>
    /// リトライ操作を受け付け、MainSceneへの遷移を開始する。
    /// </summary>
    public void Retry()
    {
        if (!TryBeginTransition())
        {
            return;
        }

        if (_diveTransition == null)
        {
            Debug.LogError(
                "ResultManager: DiveSceneTransitionが未設定です。",
                this);

            RestoreInputAfterTransitionFailure();
            return;
        }

        if (!_diveTransition.TryPlayToMainScene(_bgm))
        {
            RestoreInputAfterTransitionFailure();
        }
    }

    /// <summary>
    /// タイトルへ戻る操作を受け付け、TitleSceneへ遷移する。
    /// </summary>
    public void BackToTitle()
    {
        if (!TryBeginTransition())
        {
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        BubbleReturnTrace.StartPlayer();
#endif
        if (!BubbleSceneTransition.TryReturnToTitle(
            this, _bubbleTransitionSettings, _bgm, RestoreInputAfterTransitionFailure))
        {
            RestoreInputAfterTransitionFailure();
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        BubbleReturnTrace.Returned();
#endif
    }

    private bool TryBeginTransition()
    {
        if (!isActiveAndEnabled ||
            !_hasApplicationFocus ||
            _state != PresentationState.Ready ||
            BubbleSceneTransition.IsRunning ||
            DiveSceneTransition.IsTransitioning)
        {
            return false;
        }

        // 遷移処理より先に状態を変更し、多重実行を防ぐ。
        _state = PresentationState.Transitioning;

        SetInputLocked(true);

        return true;
    }

    private void RestoreInputAfterTransitionFailure()
    {
        _state = PresentationState.WaitingForInputRelease;

        SetInputLocked(true);
        StartInputReleaseWait();
    }
}