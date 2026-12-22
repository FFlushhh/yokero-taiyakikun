using UnityEngine;
using UnityEngine.UI;

/// <summary>入力位置を原点に、独立した寿命を持つ輪・反射・泡を描く。</summary>
public sealed class UnderwaterClickEffect : MonoBehaviour
{
    [SerializeField] private Sprite _bubbleSprite;
    [SerializeField] private UnderwaterClickSettings _settings = new();

    private sealed class Slot
    {
        public RectTransform Root;
        public Image Ring, Flash;
        public readonly Bubble[] Bubbles = new Bubble[4];
        public int Count;
        public float Age;
        public long Order;
    }

    private struct Bubble
    {
        public Image Image;
        public Vector2 Spread;
        public float Rise, Lifetime;
    }

    private readonly Slot[] _pool = new Slot[16];
    private readonly System.Random _random = new();
    private Sprite _ring, _flash;
    private long _sequence;
    private int _activeCount;
    private bool _ready;

    private void OnValidate()
    {
        if (_settings != null && !_settings.IsValid())
            Debug.LogWarning("水中演出の寸法・時間・色・泡数の範囲を確認してください。", this);
    }

    private void Awake()
    {
        if (!_bubbleSprite || _settings == null || !_settings.IsValid() || transform is not RectTransform)
        {
            Debug.LogWarning("水中演出の設定または参照が不正です。演出を停止します。", this);
            enabled = false;
            return;
        }

        _ring = MakeSprite(64, true);
        _flash = MakeSprite(8, false);
        for (int i = 0; i < _pool.Length; i++)
        {
            var root = new GameObject($"Ripple {i}", typeof(RectTransform));
            root.SetActive(false);
            root.layer = gameObject.layer;
            var slot = _pool[i] = new Slot { Root = (RectTransform)root.transform };
            slot.Root.SetParent(transform, false);
            slot.Ring = MakeImage(slot.Root, _ring, "Ring");
            for (int j = 0; j < slot.Bubbles.Length; j++)
                slot.Bubbles[j].Image = MakeImage(slot.Root, _bubbleSprite, "Bubble");
            slot.Flash = MakeImage(slot.Root, _flash, "Highlight");
        }
        _ready = true;
    }

    private static Image MakeImage(RectTransform root, Sprite sprite, string label)
    {
        var child = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        child.layer = root.gameObject.layer;
        child.transform.SetParent(root, false);
        var image = child.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static Sprite MakeSprite(int size, bool ring)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x + .5f - size / 2f, dy = y + .5f - size / 2f;
            float d = dx * dx + dy * dy;
            bool lit = ring ? d >= 29 * 29 && d <= 31 * 31 : Mathf.Abs(dx) < 1 || Mathf.Abs(dy) < 1;
            texture.SetPixel(x, y, lit ? Color.white : Color.clear);
        }
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f,
            100, 0, SpriteMeshType.FullRect);
    }

    private float Sample(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)_random.NextDouble());

    public void Play(Vector2 localPosition)
    {
        if (!_ready || !isActiveAndEnabled || !_bubbleSprite || !_settings.IsValid() ||
            !float.IsFinite(localPosition.x) || !float.IsFinite(localPosition.y)) return;

        Slot slot = _pool[0];
        foreach (Slot candidate in _pool)
        {
            if (candidate.Order == 0) { slot = candidate; break; }
            if (candidate.Order < slot.Order) slot = candidate;
        }

        if (slot.Order == 0) _activeCount++;
        slot.Order = ++_sequence;
        slot.Root.anchoredPosition = localPosition;
        slot.Age = 0;
        slot.Count = _random.Next(_settings.bubbleCountMin, _settings.bubbleCountMax + 1);
        slot.Flash.rectTransform.sizeDelta = Vector2.one * _settings.highlightSize;
        for (int i = 0; i < slot.Bubbles.Length; i++)
        {
            ref Bubble b = ref slot.Bubbles[i];
            b.Image.enabled = i < slot.Count;
            if (!b.Image.enabled) continue;
            float angle = (float)_random.NextDouble() * Mathf.PI * 2;
            b.Spread = new Vector2(Mathf.Cos(angle), .35f * Mathf.Sin(angle)) * Sample(_settings.bubbleSpreadRange);
            b.Rise = Sample(_settings.bubbleRiseRange);
            b.Lifetime = Sample(_settings.bubbleLifetimeRange);
            b.Image.rectTransform.sizeDelta = Vector2.one * Sample(_settings.bubbleSizeRange);
        }
        // LateUpdateでの押下受理直後に初期状態を描画し、次フレームから進める。
        Draw(slot);
        slot.Root.gameObject.SetActive(true);
    }

    private static float Ease(float t)
    {
        float u = 1 - t;
        return 1 - u * u * u;
    }

    private static bool Tint(Image image, Color color, float opacity)
    {
        color.a *= opacity;
        image.color = color;
        image.enabled = opacity > 0;
        return image.enabled;
    }

    private bool Draw(Slot slot)
    {
        float t = Mathf.Clamp01(slot.Age / _settings.ringDuration);
        slot.Ring.rectTransform.sizeDelta = Vector2.one *
            Mathf.Lerp(_settings.ringStartDiameter, _settings.ringEndDiameter, Ease(t));
        bool visible = Tint(slot.Ring, _settings.ringColor, 1 - t);
        float flash = 1 - Mathf.Clamp01(slot.Age / _settings.highlightDuration);
        visible |= Tint(slot.Flash, _settings.highlightColor, flash * flash);
        for (int i = 0; i < slot.Count; i++)
        {
            ref Bubble b = ref slot.Bubbles[i];
            t = Mathf.Clamp01(slot.Age / b.Lifetime);
            b.Image.rectTransform.anchoredPosition = b.Spread * Ease(t) + Vector2.up * (b.Rise * t);
            visible |= Tint(b.Image, Color.white, _settings.bubbleOpacity * (1 - Mathf.InverseLerp(.4f, 1, t)));
        }
        return visible;
    }

    private void Update() => Advance(Time.unscaledDeltaTime);

    private void Advance(float delta)
    {
        if (_activeCount == 0) return;
        foreach (Slot slot in _pool)
        {
            if (slot.Order == 0) continue;
            slot.Age += delta;
            if (Draw(slot)) continue;
            slot.Root.gameObject.SetActive(false);
            slot.Order = 0;
            _activeCount--;
        }
    }

    public void Clear()
    {
        if (_activeCount == 0) return;
        foreach (Slot slot in _pool)
        {
            slot.Order = 0;
            if (slot.Root) slot.Root.gameObject.SetActive(false);
        }
        _activeCount = 0;
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        // 外部参照の泡は残し、所有する生成物だけを解放する。
        foreach (Slot slot in _pool)
            if (slot != null && slot.Root) Destroy(slot.Root.gameObject);
        if (_ring) { Destroy(_ring.texture); Destroy(_ring); }
        if (_flash) { Destroy(_flash.texture); Destroy(_flash); }
    }
}
