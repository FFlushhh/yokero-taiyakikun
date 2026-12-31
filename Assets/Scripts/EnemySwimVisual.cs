using System.Collections.Generic;
using UnityEngine;

/// <summary>移動速度を遊泳周期に変換する。判定の有効化は EnemyController が管理する。</summary>
[DisallowMultipleComponent]
public sealed class EnemySwimVisual : MonoBehaviour
{
    // Prefab に保存済みの値を維持する。
    private enum Species
    {
        BlacktipReefShark = 0,
        Sawshark = 1,
        Bluefish = 2
    }

    [SerializeField] private Animator animator;
    [SerializeField] private PolygonCollider2D hitbox;
    [SerializeField] private Species species;

    private static readonly int Swim = Animator.StringToHash("Base Layer.Swim");
    private float _rate = 1f;
    private bool _paused;

    internal PolygonCollider2D Hitbox => hitbox;
    internal bool IsLarge => species == Species.Sawshark;

    private void Awake()
    {
        if (!animator) animator = GetComponent<Animator>();
        if (!hitbox) hitbox = GetComponent<PolygonCollider2D>();
    }

    // MainScene の背景・小物は 0～1、Player.Visual は 32767。
    // 同種内は有効化順。座標やアニメーションの更新では順序を変えない。
    private static readonly List<EnemySwimVisual> Active = new List<EnemySwimVisual>();
    private SpriteRenderer _sprite;

    private void OnEnable()
    {
        if (!TryGetComponent(out _sprite)) return;
        int index = IsLarge ? -1 : Active.FindIndex(item => item.IsLarge);
        if (index < 0) index = Active.Count;
        Active.Insert(index, this);
        RefreshOrders(index);
    }

    private void OnDisable()
    {
        int index = Active.IndexOf(this);
        if (index < 0) return;
        Active.RemoveAt(index);
        RefreshOrders(index);
    }

    private static void RefreshOrders(int start)
    {
        for (int i = start; i < Active.Count; i++)
        {
            var sprite = Active[i]._sprite;
            if (sprite) sprite.sortingOrder = i + 2;
        }
    }

    internal void Begin(int phase)
    {
        if (!animator || !animator.isActiveAndEnabled) return;
        animator.Play(Swim, 0, phase / 8f);
        // 初回描画前に選択した姿勢を反映する。
        animator.Update(0f);
    }

    internal void SetSpeed(float speed)
    {
        float rate = IsLarge ? 1f : 0.60f / Period(speed);
        if (_rate == rate) return;
        _rate = rate;
        if (!_paused && animator) animator.speed = rate;
    }

    internal void SetPaused(bool paused)
    {
        _paused = paused;
        if (animator) animator.speed = paused ? 0f : _rate;
    }

    private static float Period(float speed)
    {
        if (speed <= 2f) return Mathf.Lerp(0.75f, 0.68f, (speed - 1.5f) * 2f);
        if (speed <= 2.5f) return Mathf.Lerp(0.68f, 0.60f, (speed - 2f) * 2f);
        if (speed <= 3f) return Mathf.Lerp(0.60f, 0.55f, (speed - 2.5f) * 2f);
        return Mathf.Lerp(0.55f, 0.50f, (speed - 3f) * 2f);
    }
}
