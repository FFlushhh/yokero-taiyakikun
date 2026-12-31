using UnityEngine;

/// <summary>
/// 敵（通常 / 大型）の生成管理
/// - スポーン間隔、難易度に応じた速度設定、大型敵発生タイミングなどを管理
/// - 元の生成ロジックを踏襲しつつ、GameManager の取得を FindObjectOfType で安定させています
/// </summary>
public class EnemySpawner : MonoBehaviour
{
    [Header("Prefabs & Player")]
    [SerializeField] private GameObject enemyPrefab;      
    [SerializeField] private GameObject largeEnemyPrefab; 
    [SerializeField] private Transform player;            

    [Header("Bluefish")]
    [SerializeField] private GameObject bluefishPrefab;
    [Tooltip("アミキリの出現間隔（秒）。短いほど頻繁に出現し、0で停止します。")]
    [SerializeField, Min(0f)] private float bluefishSpawnInterval = 0.6f;

    [Header("Spawn Timing")]
    [SerializeField] private float maxSpawnInterval = 1f;
    [SerializeField] private float minSpawnInterval = 0.2f; 
    [SerializeField] private float largeSpawnInterval = 5f; 
    [SerializeField] private float largeStartTime = 46f;    
    [SerializeField] private float largeBaseSpeed = 9f;     

    [Header("Enemy Speed Settings")]
    [SerializeField] private float minBaseSpeed = 1.5f;     
    [SerializeField] private float maxBaseSpeed = 3.5f;     
    [SerializeField] private float speedGrowth = 0.15f;     

    private float _spawnTimer = 0f;        
    private float _timer = 0f;             
    private float _largeEnemyTimer = 0f;   
    private GameManager _gameManager;

    // 演出の抽選で出現数・座標・速度の乱数列を変えない。
    private readonly System.Random _phases = new System.Random(1701);
    private readonly System.Random _bluefishRandom = new System.Random();
    private float _bluefishTimer;
    private Camera _mainCamera;
    [SerializeField] private AudioSource _LargeEnemySpawnSE;

    private void Start()
    {
        // 安定的に GameManager を取得（推奨: FindFirstObjectByType に変更）
        _gameManager = FindFirstObjectByType<GameManager>();

        if (_gameManager != null)
        {
            _timer = _gameManager.debugStartTime;
        }

        // Camera.main のキャッシュ（頻繁に呼ぶため）
        _mainCamera = Camera.main;
        if (_mainCamera == null)
            Debug.LogWarning("EnemySpawner: Camera.main が見つかりません。");
    }

    private void Update()
    {
        // 変更：ゲーム開始前は生成しないようにする
        if (_gameManager != null && (!_gameManager.GameStarted || _gameManager.IsEnding))
        {
            return;
        }

        float delta = Time.deltaTime;
        _timer += delta;
        _largeEnemyTimer += delta;
        _spawnTimer += delta;

        float difficultyFactor = GameDifficulty.Evaluate(_timer);

        // 通常敵生成：非線形な補間を使用（元ロジック維持）
        float spawnInterval = Mathf.Lerp(maxSpawnInterval, minSpawnInterval,
                                        Mathf.Sin(difficultyFactor * Mathf.PI / 2f));

        if (_spawnTimer >= spawnInterval)
        {
            _spawnTimer = 0f;

            int spawnCount = Random.Range(1, 3); 
            for (int i = 0; i < spawnCount; i++)
            {
                SpawnEnemy(difficultyFactor);
            }
        }

        // ツマグロの波とは独立して、一定間隔で1匹ずつ送り出す。
        if (bluefishPrefab && bluefishSpawnInterval > 0f)
        {
            _bluefishTimer += delta;
            if (_bluefishTimer >= bluefishSpawnInterval)
            {
                _bluefishTimer %= bluefishSpawnInterval;
                SpawnSmallEnemy(difficultyFactor, bluefishPrefab, true);
            }
        }

        // 大型敵生成
        if (_timer >= largeStartTime && _largeEnemyTimer >= largeSpawnInterval)
        {
            _largeEnemyTimer = 0f;
            int largeCount = Random.Range(1, 3); 
            for (int i = 0; i < largeCount; i++)
            {
                SpawnLargeEnemy();
            }
        }
    }


    private void SpawnEnemy(float difficultyFactor)
    {
        SpawnSmallEnemy(difficultyFactor, enemyPrefab, false);
    }

    private void SpawnSmallEnemy(float difficultyFactor, GameObject prefab, bool straight)
    {
        if (_mainCamera == null) _mainCamera = Camera.main;
        if (_mainCamera == null)
        {
            Debug.LogWarning("SpawnEnemy: Camera が見つかりません。");
            return;
        }

        Vector3 min = _mainCamera.ViewportToWorldPoint(new Vector3(0, 0, 0));
        Vector3 max = _mainCamera.ViewportToWorldPoint(new Vector3(1, 1, 0));
        float margin = 0.5f;

        float y = straight
            ? Mathf.Lerp(min.y + margin, max.y - margin, (float)_bluefishRandom.NextDouble())
            : Random.Range(min.y + margin, max.y - margin);
        float spawnX = max.x + margin;

        Vector3 spawnPos = new Vector3(spawnX, y, 0f);
        GameObject enemy = Instantiate(prefab, spawnPos, Quaternion.identity);

        EnemyController ec = enemy.GetComponent<EnemyController>();
        if (ec != null)
        {
            float baseSpeedFromDifficulty = Mathf.Lerp(minBaseSpeed, maxBaseSpeed, difficultyFactor);
            float speedScale = straight
                ? Mathf.Lerp(0.9f, 1.1f, (float)_bluefishRandom.NextDouble())
                : Random.Range(0.9f, 1.1f);

            ec.InitializeSettings(
                baseSpeedFromDifficulty * speedScale,
                speedGrowth,
                straight ? 0f : 0.3f + 0.2f * difficultyFactor,
                straight ? 0f : 0.05f + 0.1f * difficultyFactor,
                player,
                straight ? Vector3.left : (Vector3?)null
            );
            ec.BeginEntry(_mainCamera, false, (straight ? _bluefishRandom : _phases).Next(8));
        }
    }

    // 大型敵生成処理（元ロジックを踏襲）
    private void SpawnLargeEnemy()
    {
        if (_mainCamera == null) _mainCamera = Camera.main;
        if (_mainCamera == null)
        {
            Debug.LogWarning("SpawnLargeEnemy: Camera が見つかりません。");
            return;
        }

        Vector3 min = _mainCamera.ViewportToWorldPoint(new Vector3(0, 0, 0));
        Vector3 max = _mainCamera.ViewportToWorldPoint(new Vector3(1, 1, 0));
        float margin = 0.5f;

        float y = Random.Range(min.y + margin, max.y - margin);
        float spawnX = max.x + 1.55f;

        Vector3 spawnPos = new Vector3(spawnX, y, 0f);
        // 全姿勢で吻まで画面外に収め、この位置から一度だけ狙う。
        if (!player)
        {
            Debug.LogWarning("SpawnLargeEnemy: Player が見つかりません。", this);
            return;
        }

        Vector3 toPlayer = (player.position - spawnPos).normalized;
        float angle = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg + 180f;
        GameObject enemy = Instantiate(largeEnemyPrefab, spawnPos, Quaternion.Euler(0f, 0f, angle));
        if (enemy.TryGetComponent(out EnemyController ec))
        {
            ec.InitializeSettings(largeBaseSpeed, 0f, 0f, 0f, player, toPlayer);
            ec.BeginEntry(_mainCamera, true, _phases.Next(8));
        }
    }
}

/// <summary>通常敵の生成と背景の加速に共通の難易度曲線。</summary>
internal static class GameDifficulty
{
    private const float Phase = 30f;
    private const float FirstPeak = 0.3f;

    internal static float Evaluate(float seconds)
    {
        if (seconds <= Phase)
            return FirstPeak * (seconds / Phase);
        if (seconds <= 2f * Phase)
            return FirstPeak + (1f - FirstPeak) * ((seconds - Phase) / Phase);
        return 1f;
    }

    // 区間ごとの台形面積。フレーム落ちで境界をまたいでも累積距離を保つ。
    internal static double Integral(double seconds)
    {
        if (seconds <= 0d) return 0d;
        if (seconds <= Phase)
            return FirstPeak * seconds * seconds / (2d * Phase);

        double firstArea = FirstPeak * (double)Phase / 2d;
        double span = System.Math.Min(seconds - Phase, Phase);
        double secondArea = span * (FirstPeak + (1d - FirstPeak) * span / (2d * Phase));
        return firstArea + secondArea + System.Math.Max(0d, seconds - 2d * Phase);
    }
}
