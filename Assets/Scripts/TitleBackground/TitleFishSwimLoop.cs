using UnityEngine;

/// <summary>
/// 魚影を画面外から画面外へ通常時は一定速度で移動させ、見えない位置で折り返す
/// 開始・終了の両方が完全に画面外となる座標を設定すること
/// </summary>
[DisallowMultipleComponent]
public sealed class TitleFishSwimLoop : MonoBehaviour
{
    [SerializeField] private Vector2 _startLocalPosition = new Vector2(15f, -0.6f);
    [SerializeField] private Vector2 _endLocalPosition = new Vector2(-15f, -0.6f);
    [SerializeField, Min(1f)] private float _travelSeconds = 40f;
    [SerializeField, Min(0f)] private float _verticalAmplitude = 0.06f;
    [SerializeField, Min(0.1f)] private float _bobPeriodSeconds = 9f;
    [SerializeField, Range(0f, 1f)] private float _initialProgress = 0f;

    [SerializeField] private TitleFishEscapeSettings _escape;
    private double _travel, _bob, _elapsed;
    private float _offset, _velocity, _origin, _tangent, _angle;
    private float _speed = 1, _startSpeed;
    private int _direction;
    private Quaternion _rotation;
    private bool _initialized;
    private SpriteRenderer _sprite;
    private bool _returning;
    private bool MovingRight => (_endLocalPosition.x > _startLocalPosition.x) != _returning;
    public bool Escaping { get; private set; }

    private void OnEnable()
    {
        _rotation = transform.localRotation;
        _sprite = GetComponent<SpriteRenderer>();
        SetLeg(false);
        _initialized = true;
        _travel = _bob = _initialProgress * Mathf.Max(1, _travelSeconds);
        ClearEscape();
    }

    private void SetLeg(bool returning)
    {
        _returning = returning;
        // 原画は左向き。判定も同じ flipX を使って画像座標へ逆変換する。
        if (_sprite) _sprite.flipX = MovingRight;
    }

    private void OnDisable()
    {
        ClearEscape();
        _initialized = false;
    }

    private static readonly Unity.Profiling.ProfilerMarker Motion = new("TitleFish.Advance");

    private void Update()
    {
        using var sample = Motion.Auto();
        Advance(Time.unscaledDeltaTime);
    }

    private static readonly Unity.Profiling.ProfilerMarker Escape = new("TitleFish.Escape");

    public bool TryEscape(float y)
    {
        using var sample = Escape.Auto();
        if (!_initialized || !isActiveAndEnabled || !_escape.Valid || !float.IsFinite(y) || y < 0 || y > 1 ||
            (Escaping && _elapsed < _escape.cooldown)) return false;

        _direction = y > .55f ? -1 : y < .45f ? 1 : _direction > 0 ? -1 : 1;
        _startSpeed = _speed;
        _origin = _offset;
        // 目標を通り越さない範囲で再入力直前の接線を引き継ぐ。
        float delta = _direction * _escape.height - _origin;
        _tangent = Mathf.Clamp(_velocity * _escape.peak, Mathf.Min(0, 3 * delta), Mathf.Max(0, 3 * delta));
        _elapsed = 0;
        Escaping = true;
        return true;
    }

    public void ClearEscape()
    {
        if (!_initialized) return;
        _direction = 0;
        ResetMotion();
        ApplyPosition();
    }

    private void ResetMotion()
    {
        Escaping = false;
        _speed = 1;
        _elapsed = 0;
        _angle = _offset = _velocity = 0;
        transform.localRotation = _rotation;
    }

    private void Advance(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0) return;
        double period = Mathf.Max(1, _travelSeconds);
        if (Escaping && !_escape.Valid) ResetMotion();
        double step = dt;
        if (Escaping)
            step += _escape.Extra(_elapsed + dt, _startSpeed) - _escape.Extra(_elapsed, _startSpeed);

        if (_travel + step >= period)
        {
            // 画面外で逃避を終え、境界を越えた残り時間だけ通常速度で進む。
            double remaining = period - _travel;
            double crossing = remaining;
            if (Escaping)
            {
                double lo = 0, hi = System.Math.Min(dt, System.Math.Min(remaining, _escape.speedEnd));
                double before = _escape.Extra(_elapsed, _startSpeed);
                if (hi + _escape.Extra(_elapsed + hi, _startSpeed) - before < remaining)
                    crossing = remaining - (_escape.Extra(_escape.speedEnd, _startSpeed) - before);
                else
                {
                    for (int i = 0; i < 32; i++)
                    {
                        double mid = (lo + hi) * .5;
                        if (mid + _escape.Extra(_elapsed + mid, _startSpeed) - before < remaining) lo = mid;
                        else hi = mid;
                    }
                    crossing = hi;
                }
            }
            // 最初の折り返し後に複数回横断した場合も、往復周期の剰余から向きを決める。
            double rest = System.Math.Max(0, dt - crossing) % (2 * period);
            if (rest < period) SetLeg(!_returning);
            _travel = _bob = rest % period;
            ClearEscape();
            return;
        }

        _travel += step;
        _bob += dt;
        if (Escaping)
        {
            _elapsed += dt;
            if (_elapsed >= _escape.duration) ResetMotion();
            else Evaluate((float)_elapsed, dt);
        }
        ApplyPosition();
    }

    private void Evaluate(float time, float dt)
    {
        var s = _escape;
        _speed = time < s.accelerate
            ? Mathf.SmoothStep(_startSpeed, s.multiplier, time / s.accelerate)
            : Mathf.SmoothStep(s.multiplier, 1, (time - s.holdEnd) / (s.speedEnd - s.holdEnd));
        bool outward = time < s.peak;
        float width = outward ? s.peak : s.duration - s.peak;
        float u = Mathf.Clamp01((outward ? time : time - s.peak) / width);
        float target = _direction * s.height;
        float from = outward ? _origin : target;
        float change = outward ? target - from : -target;
        float tangent = outward ? _tangent : 0;
        _offset = from + change * u * u * (3 - 2 * u) + tangent * u * (1 - u) * (1 - u);
        _velocity = (1 - u) * (6 * change * u + tangent * (1 - 3 * u)) / width;
        float vx = Mathf.Abs(_endLocalPosition.x - _startLocalPosition.x) * _speed / Mathf.Max(1, _travelSeconds);
        float desired = Mathf.Clamp(Mathf.Atan2(MovingRight ? _velocity : -_velocity, vx) * Mathf.Rad2Deg, -s.tilt, s.tilt);
        _angle = Mathf.Lerp(_angle, desired, 1 - Mathf.Exp(-dt / .05f));
        transform.localRotation = _rotation * Quaternion.Euler(0, 0, _angle);
    }

    private void ApplyPosition()
    {
        float progress = (float)(_travel / Mathf.Max(1, _travelSeconds));
        var p = _returning ? Vector2.Lerp(_endLocalPosition, _startLocalPosition, progress)
                           : Vector2.Lerp(_startLocalPosition, _endLocalPosition, progress);
        p.y += _verticalAmplitude * Mathf.Sin(2 * Mathf.PI * (float)_bob / Mathf.Max(.1f, _bobPeriodSeconds)) + _offset;
        transform.localPosition = p;
    }
}
