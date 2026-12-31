using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem; // Mouse.current を使う
using System.Collections;

/// <summary>
/// MainScene の基礎管理クラス（変更版）
/// - プレゲームシーケンス（プレイヤー登場 → マウスワープ → READY/START 表示）を追加
/// - ゲーム開始は GameStarted = true を起点にする
/// - 背景の加速はゲーム開始後の経過時間に合わせる
/// </summary>
public class GameManager : MonoBehaviour
{
    internal const float GameClearTime = 60f;

    [Header("References")]
    [SerializeField] private AudioSource _bgm;
    [SerializeField] private AudioSource _startSE;
    public Transform player;
    public TMP_Text survivalTimeText;

    [Header("Pre-Start UI")]
    public TMP_Text readyText; // Inspector にセット（空文字にしておく）

    [Header("Pre-Start Settings")]
    public float entranceSpeed = 7f; // プレイヤー登場の速さ（ワールド単位）
    public float entranceOffscreenMargin = 0.5f; // 画面左からどれだけ外に出た位置から出現させるか（ワールド単位）
    public float readyDuration = 1.0f; // READY 表示時間
    public float startFlashDuration = 0.5f; // START 表示時間

    [Header("Game Settings")]
    public float forcedEndTime = 180f; // 3分で強制終了
    public float debugStartTime = 0f;   // デバッグ用：経過時間の初値
    
    [Tooltip("背景3層共通の最大速度倍率。比較用に再生前に設定し、1で等速。")]
    [SerializeField, Min(1f)] private float _maxBackgroundSpeedMultiplier = 1f;

    internal float MaxBackgroundSpeedMultiplier => _maxBackgroundSpeedMultiplier;

    [Header("Game Over Transition")]
    [SerializeField] private GameOverTransition _gameOverTransition;

    private float _startTime;
    private bool _gameOver = false;
    public bool GameOver => _gameOver;
    private bool _hitPending;
    private bool _physicsHitPending;
    public bool IsEnding => _hitPending || _gameOver;

    private bool _gameStarted = false;
    public bool GameStarted => _gameStarted;

    /// <summary>
    /// ゲーム開始後の経過時間を秒単位で取得する
    /// 開始前は0秒を返す。
    /// </summary>
    public float ElapsedGameTime =>
        _gameStarted
            ? Mathf.Max(0f, Time.time - _startTime)
            : 0f;

    private Camera _mainCamera;
    private PlayerController _playerController;

    private void Awake()
    {
        // 新しいゲーム開始時に前回の終了理由を破棄する。
        GameOverReasonContext.Clear();
        
        _mainCamera = Camera.main;

        if (_mainCamera == null || player == null)
        {
            Debug.LogWarning(
                "GameManager: PlayerまたはMain Cameraが見つかりません。",
                this);

            return;
        }

        // MainSceneが最初に描画される前に、
        // プレイヤーを画面左端の外へ配置する。
        float cameraDistance = Mathf.Abs(
            _mainCamera.transform.position.z - player.position.z);

        Vector3 leftCenterWorld = _mainCamera.ViewportToWorldPoint(
            new Vector3(0f, 0.5f, cameraDistance));

        float startX =
            leftCenterWorld.x - entranceOffscreenMargin;

        player.position = new Vector3(
            startX,
            leftCenterWorld.y,
            player.position.z);
    }
    
    private IEnumerator Start()
    {
        _mainCamera = Camera.main;

        // プレイヤーのControllerを取得する。
        if (player != null)
        {
            _playerController =
                player.GetComponent<PlayerController>();

            if (_playerController == null)
            {
                Debug.LogWarning(
                    "GameManager: PlayerControllerが見つかりません。",
                    this);
            }
        }
        else
        {
            Debug.LogWarning(
                "GameManager: playerが未設定です。",
                this);
        }

        // 初期状態ではプレイヤーを操作できないようにする。
        if (_playerController != null)
        {
            _playerController.SetMovementEnabled(false);
        }

        if (readyText != null)
        {
            readyText.text = "";
        }

        // 水中ダイブ演出が終了するまで待機する。
        // MainSceneを直接実行した場合は待機しない。
        while (DiveSceneTransition.IsTransitioning)
        {
            yield return null;
        }

        // 新しいゲーム開始時の時間設定を正常化する。
        Time.timeScale = 1f;

        // 既存のBGM再生処理。
        if (_bgm != null)
        {
            _bgm.loop = true;
            _bgm.Play();
        }

        // フェードイン完了後、既存の登場演出を開始する。
        yield return StartCoroutine(PreStartSequence());
    }

    void Update()
    {
        if (!IsEnding && _gameStarted)
        {
            if (UpdateClock() >= TimeLimit)
                EndGameForced();
        }
        else if (_physicsHitPending)
        {
            // Trigger 内の時刻は物理ステップ基準。描画フレームの時刻で決着を付ける。
            _physicsHitPending = false;
            ResolveHit();
        }
        else if (!_gameStarted && survivalTimeText != null)
        {
            survivalTimeText.text = "<mspace=0.72em>0.00</mspace>";
        }
    }

    private int TimeLimit => SurvivalRecord.ToCentiseconds(forcedEndTime);

    private int UpdateClock()
    {
        int score = Mathf.Min(SurvivalRecord.ToCentiseconds(ElapsedGameTime), TimeLimit);
        if (survivalTimeText != null)
            survivalTimeText.text = $"<mspace=0.72em>{SurvivalRecord.Format(score)}</mspace>";
        return score;
    }

    /// <summary>
    /// プレゲーム処理：プレイヤー登場 → マウスワープ → READY/START 表示 → ゲーム開始
    /// </summary>
    private IEnumerator PreStartSequence()
    {
        // safety
        if (_mainCamera == null)
            _mainCamera = Camera.main;
        if (_mainCamera == null)
        {
            Debug.LogWarning("GameManager: Camera.main が見つかりません。PreStartSequence を中断します。");
            yield break;
        }

        if (player == null)
        {
            Debug.LogWarning("GameManager: player が未設定です。PreStartSequence を中断します。");
            yield break;
        }

        // --- 1) プレイヤーを画面左端中央（画面外）に配置 ---
        // camera の viewport (0, 0.5) の y を基準に中央にする
        float camDistance = Mathf.Abs(_mainCamera.transform.position.z);
        Vector3 leftCenterWorld = _mainCamera.ViewportToWorldPoint(new Vector3(0f, 0.5f, camDistance));
        Vector3 centerWorld = _mainCamera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, camDistance));

        // プレイヤーの幅を考慮してもう少し左にする（margin）
        float startX = leftCenterWorld.x - entranceOffscreenMargin;
        Vector3 startPos = new Vector3(startX, leftCenterWorld.y, player.position.z);
        Vector3 targetPos = new Vector3(centerWorld.x, centerWorld.y, player.position.z);

        // 移動：左端から中央へ一定速度で移動
        while (Vector3.Distance(player.position, targetPos) > 0.01f)
        {
            player.position = Vector3.MoveTowards(player.position, targetPos, entranceSpeed * Time.deltaTime);
            yield return null;
        }
        player.position = targetPos; // 確実に中央に

        // --- 2) マウスポインタをプレイヤーの中央に配置 ---
        // world -> screen
        Vector3 playerScreenPos = _mainCamera.WorldToScreenPoint(player.position);
        if (Mouse.current != null)
        {
            // WarpCursorPosition expects Vector2 screen coordinates
            Mouse.current.WarpCursorPosition(playerScreenPos);
            // 一瞬待ってから InputSystem の状態を更新（必要に応じ）
            yield return null;
        }
        else
        {
            // InputSystem のマウスが無い場合は何もしない
        }

        // --- 3) PlayerController の内部前フレーム座標を合わせる ---
        if (_playerController != null)
        {
            _playerController.SetLastMouseWorldPos(player.position);
        }

        // // --- 4) READY -> START 表示 --- (点滅)
        // if (readyText != null)
        // {
        //     readyText.gameObject.SetActive(true);

        //     // READY を点滅（ReadyDurationの間に2回点滅 = ON→OFF→ON→OFF）
        //     int blinkCount = 2;
        //     float singleBlinkDuration = readyDuration / (blinkCount * 2f); // ON/OFFで1サイクル
        //     for (int i = 0; i < blinkCount; i++)
        //     {
        //         readyText.text = "READY...";
        //         yield return new WaitForSeconds(singleBlinkDuration);
        //         readyText.text = "";
        //         yield return new WaitForSeconds(singleBlinkDuration);
        //     }

        //     // START を点滅せずに点灯
        //     readyText.text = "START!";
        //     yield return new WaitForSeconds(startFlashDuration);

        //     // 非表示にする
        //     readyText.text = "";
        //     readyText.gameObject.SetActive(false);
        // }
        // else
        // {
        //     // readyText が無ければ少しだけ待機してから開始
        //     yield return new WaitForSeconds(0.2f);
        // }

        // --- 4) よ〜い -> スタート！ 表示 --- (フェードイン・アウト)
        if (readyText != null)
        {
            readyText.gameObject.SetActive(true);

            // 準備メッセージのフェードイン・アウト
            int blinkCount = 2;
            float singleCycle = readyDuration / blinkCount; // 1周期の長さ
            float halfCycle = singleCycle / 2f;             // IN/OUT 各半分

            for (int i = 0; i < blinkCount; i++)
            {
                // フェードイン
                readyText.text = "よ〜い";
                float t = 0f;
                while (t < halfCycle)
                {
                    t += Time.deltaTime;
                    float alpha = Mathf.Lerp(0f, 1f, t / halfCycle);
                    SetTextAlpha(readyText, alpha);
                    yield return null;
                }

                // フェードアウト
                t = 0f;
                while (t < halfCycle)
                {
                    t += Time.deltaTime;
                    float alpha = Mathf.Lerp(1f, 0f, t / halfCycle);
                    SetTextAlpha(readyText, alpha);
                    yield return null;
                }
            }

            // 開始メッセージを点滅させずに表示
            readyText.text = "スタート！";
            SetTextAlpha(readyText, 1f);
            yield return new WaitForSeconds(startFlashDuration);

            // 非表示にする
            readyText.text = "";
            readyText.gameObject.SetActive(false);
        }
        else
        {
            yield return new WaitForSeconds(0.2f);
        }

        // --- 5) ゲーム開始処理 ---
        _gameStarted = true;
        _startTime = Time.time - debugStartTime;

        // 開始SE 再生
        if (_startSE != null)
            _startSE.Play();

        // プレイヤーの操作を有効化
        if (_playerController != null)
            _playerController.SetMovementEnabled(true);

        // // 背景スクロール開始（シーン内の Done_BGScroller を全て StartScroll）
        // Done_BGScroller[] scrollers = FindObjectsOfType<Done_BGScroller>();
        // foreach (var s in scrollers)
        //     s.StartScroll();

        // （必要あれば）敵スポナーも GameStarted を見て生成を開始するのでここでは特に操作しない

        yield break;
    }
    
    /// <summary>
    /// TMP_Text のアルファ値（透明度）を変更する
    /// </summary>
    private void SetTextAlpha(TMP_Text text, float alpha)
    {
        if (text == null) return;
        Color c = text.color;
        c.a = alpha;
        text.color = c;
    }

    /// <summary>
    /// プレイヤーが敵に衝突した際のゲームオーバー処理。
    /// 生存時間を確定・保存し、ゲーム進行を停止して演出を開始する。
    /// </summary>
    public void PlayerHit()
    {
        // 衝突判定が複数回発生しても処理は1回だけ。
        if (IsEnding)
            return;

        _hitPending = true;

        // プレイヤー操作を停止する。
        if (_playerController != null)
        {
            _playerController.StopOnHit();
        }

        // 既に出現している敵の移動を停止する。
        // 新しい敵の生成は、EnemySpawnerのIsEnding判定で停止する。
        EnemyController[] enemies =
            FindObjectsByType<EnemyController>(
                FindObjectsSortMode.None);

        foreach (EnemyController enemy in enemies)
        {
            enemy.enabled = false;
        }

        if (Time.inFixedTimeStep)
            _physicsHitPending = true;
        else
            ResolveHit();
    }

    private void ResolveHit()
    {
        int score = UpdateClock();
        if (score >= TimeLimit)
        {
            _hitPending = false;
            EndGameForced();
            return;
        }

        StartCoroutine(FinishHitAfterRender(score));
    }

    private IEnumerator FinishHitAfterRender(int score)
    {
        // 物理更新中の接触でも、接触姿勢を描画してから終了する。
        // バッチ実行では描画されないため、次フレームまで待つ。
        if (Application.isBatchMode)
            yield return null;
        else
            yield return new WaitForEndOfFrame();

        _gameOver = true;
        _hitPending = false;
        GameOverReasonContext.SetReason(GameOverReason.EnemyCollision);
        PlayerPrefs.SetInt(ScoreKeys.LastTime, score);
        PlayerPrefs.Save();

        // ゲームBGMを停止する。
        if (_bgm != null)
        {
            _bgm.Stop();
        }

        // Sceneへ即時遷移せず、ゲームオーバー演出を開始する。
        if (_gameOverTransition != null)
        {
            _gameOverTransition.Play(score);
        }
        else
        {
            // 参照漏れがあってもゲーム進行が止まったままにならないようにする。
            Debug.LogError(
                "GameManager: GameOverTransitionが未設定です。",
                this);

            SceneManager.LoadScene("ResultScene");
        }
    }

    /// <summary>
    /// 強制終了（タイムアップ）時の処理
    /// </summary>
    void EndGameForced()
    {
        if (IsEnding) return;

        _gameOver = true;

        // 制限時間によるゲーム終了を記録する。
        GameOverReasonContext.SetReason(
            GameOverReason.TimeLimit);

        PlayerPrefs.SetInt(ScoreKeys.LastTime, TimeLimit);
        PlayerPrefs.Save();

        if (_bgm != null) _bgm.Stop();

        SceneManager.LoadScene("ResultScene");
    }
}
