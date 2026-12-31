using System.Collections;
using Yokero.Collision;
using UnityEngine;

/// <summary>
/// 敵オブジェクトの挙動（移動 / 加速 / プレイヤー側へのカーブ / 画面外削除）を担当
/// - 固定方向（大型敵）と追尾（通常敵）を切り替え
/// - 初期速度、加速率、カーブ量などは InitializeSettings で外部から設定可能
/// </summary>
public class EnemyController : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private float baseSpeed = 2f;        // スポーン時の初期速度
    [SerializeField] private float speedGrowth = 0.2f;    // 経過時間ごとの加速率
    [SerializeField] private float followRadius = 4f;     // プレイヤーを追尾する半径
    [SerializeField] private float maxCurve = 0.3f;       // プレイヤー接近時のカーブ量（最大）
    [SerializeField] private float minCurve = 0.05f;      // プレイヤー遠距離時のカーブ量（最小）

    [Header("References")]
    public Transform Player;                              // プレイヤー参照（Inspector でセット）

    // 大型敵用：固定方向で直線移動（null なら追尾判定を行う）
    [HideInInspector] public Vector3? FixedDirection = null;

    private Collider2D[] _colliders;
    private PlayerCollision _playerCollision;
    private readonly PlayerPathCollision2D.MotionSweep _sweep = new PlayerPathCollision2D.MotionSweep();
    private Camera _mainCamera;
    private float _spawnTime;   // スポーン時刻
    private float _initialY;    // 初期Y座標（上下移動制御に使う場合に利用可）
    private SpriteRenderer _sr; // スプライトレンダラ（画面外判定の精度向上用）

    private EnemySwimVisual _swim;
    private PolygonCollider2D _pendingHitbox;
    private Vector3 _entryPoint;
    private int _stationaryFrame = -1;
    private bool _waitingForRender;
    private const float EntryInset = 2f / 1920f;

    private void Awake()
    {
        _swim = GetComponent<EnemySwimVisual>();
        _sr = GetComponent<SpriteRenderer>();
        _colliders = GetComponents<Collider2D>();
        SetPlayer(Player);
    }

    private void SetPlayer(Transform player)
    {
        Player = player;
        _playerCollision = player ? player.GetComponent<PlayerCollision>() : null;
    }

    private void OnDisable()
    {
        if (_swim) _swim.SetPaused(true);
    }

    private void OnEnable()
    {
        if (_swim) _swim.SetPaused(false);
    }

    internal void BeginEntry(Camera view, bool large, int phase)
    {
        if (large) _stationaryFrame = Time.frameCount;
        if (!_swim) return;
        if (_swim.IsLarge != large || !_swim.Hitbox || !_sr || !_sr.sprite)
        {
            Debug.LogError("敵の種類または遊泳用の参照が不正です。", this);
            return;
        }

        _mainCamera = view;
        _pendingHitbox = _swim.Hitbox;
        _pendingHitbox.enabled = false;
        // 原画左上から測った口先・吻芯を、中央ピボットのローカル座標に直す。
        Vector3 nose = large ? new Vector3(-313f, -31.5f) : new Vector3(-132f, -20f);
        _entryPoint = nose / _sr.sprite.pixelsPerUnit;
        _swim.SetPaused(!isActiveAndEnabled);
        _swim.Begin(phase);
        TryEnableHitbox();
    }

    private void TryEnableHitbox()
    {
        if (!_pendingHitbox || !_mainCamera || _waitingForRender) return;
        Vector3 point = _mainCamera.WorldToViewportPoint(transform.TransformPoint(_entryPoint));
        if (point.z > 0f && point.x >= 0f && point.x <= 1f - EntryInset &&
            point.y >= 0f && point.y <= 1f)
        {
            _waitingForRender = true;
            StartCoroutine(EnableAfterEntryFrame());
        }
    }

    private IEnumerator EnableAfterEntryFrame()
    {
        if (Application.isBatchMode)
            yield return null;
        else
            yield return new WaitForEndOfFrame();

        _waitingForRender = false;
        if (isActiveAndEnabled && _pendingHitbox && _sr.enabled &&
            (Application.isBatchMode || _sr.isVisible))
        {
            _pendingHitbox.enabled = true;
            _pendingHitbox = null;
        }
    }

    private void Start()
    {
        if (!_mainCamera) _mainCamera = Camera.main;
        _initialY = transform.position.y;
        _spawnTime = Time.time;
    }

    private void Update()
    {
        if (_stationaryFrame == Time.frameCount || _waitingForRender) return;

        Vector3 direction = Vector3.left; // 基本は左方向

        if (FixedDirection.HasValue)
        {
            // 大型敵：固定方向で直進
            direction = FixedDirection.Value.normalized;
        }
        else if (Player != null)
        {
            float distanceToPlayer = Vector3.Distance(transform.position, Player.position);

            if (distanceToPlayer < followRadius)
            {
                // 距離に応じてカーブ量を変化（近ければ maxCurve、遠ければ minCurve）
                float curveAmount = Mathf.Lerp(maxCurve, minCurve, distanceToPlayer / followRadius);
                Vector3 toPlayer = (Player.position - transform.position).normalized;
                direction = Vector3.Lerp(Vector3.left, toPlayer, curveAmount).normalized;
            }
        }

        // 経過時間に応じて加速
        float elapsed = Time.time - _spawnTime;
        float currentSpeed = baseSpeed + elapsed * speedGrowth;
        if (_swim) _swim.SetSpeed(currentSpeed);
        Vector3 movement = direction * currentSpeed * Time.deltaTime;

        // --- 移動方向に合わせた回転（左向き素材共通） ---
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 180f;
        // 低fpsでも、判定が無効なまま画面奥まで飛び込ませない。
        // 最初の描画位置を右端の帯に収め、次の移動からCastを行う。
        if (_pendingHitbox && _mainCamera && movement.x < 0f)
        {
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
            float noseX = transform.TransformPoint(_entryPoint).x;
            float limit = _mainCamera.ViewportToWorldPoint(new Vector3(1f - 2f * EntryInset, 0f, 0f)).x;
            if (noseX > limit && noseX + movement.x < limit)
                movement *= (noseX - limit) / -movement.x;
        }

        float fraction = 1f;
        bool hit = false;
        if (_playerCollision != null)
        {
            foreach (Collider2D shape in _colliders)
            {
                if (_sweep.TryGetContact(shape, movement, angle, "Player", out float t))
                {
                    fraction = Mathf.Min(fraction, t);
                    hit = true;
                }
            }
        }

        float stopAngle = Mathf.LerpAngle(transform.eulerAngles.z, angle, fraction);
        transform.SetPositionAndRotation(transform.position + movement * fraction,
            Quaternion.Euler(0f, 0f, stopAngle));
        if (hit)
        {
            _playerCollision.ReportEnemyHit();
            return;
        }

        // --- 画面外に出たら削除 ---
        if (_mainCamera == null) _mainCamera = Camera.main;
        if (_mainCamera == null)
            return;

        TryEnableHitbox();
        Vector3 min = _mainCamera.ViewportToWorldPoint(new Vector3(0, 0, 0));
        float margin = transform.localScale.y / 2f;
        if (_sr != null)
            margin = _sr.bounds.extents.x;

        if (transform.position.x < min.x - margin || transform.position.x > min.x + 100f)
        {
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// 外部から速度・カーブ・参照プレイヤー・固定方向を設定する
    /// </summary>
    public void InitializeSettings(float initialSpeed, float growth, float maxCurveValue, float minCurveValue, Transform player, Vector3? fixedDir = null)
    {
        baseSpeed = initialSpeed;
        if (_swim) _swim.SetSpeed(initialSpeed);
        speedGrowth = growth;
        maxCurve = maxCurveValue;
        minCurve = minCurveValue;
        // スポーン時はAwakeの後にプレイヤーが設定される。
        SetPlayer(player);
        FixedDirection = fixedDir;
    }
}
