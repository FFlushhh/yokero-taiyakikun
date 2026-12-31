using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>背景の押下とタイトルの海藻へのカーソル移動を受理する。既存UIや泡の入力は消費しない。</summary>
[RequireComponent(typeof(UnderwaterClickEffect))]
public sealed class UnderwaterClickController : MonoBehaviour
{
    private enum SceneType { Title, Result }
    [SerializeField] private SceneType _sceneType;
    [SerializeField] private Canvas _canvas;
    [SerializeField] private Canvas _titleDisplay;
    [SerializeField] private TitleBubblePopController _bubblePopController;
    [SerializeField] private ResultManager _resultManager;
    [SerializeField] private TitleFishInteraction _fish;
    [SerializeField] private TitleSeaweedInteraction _seaweed;

    private System.Func<Vector2, bool> _uiFilter;
    private UnderwaterClickEffect _effect;
    private RectTransform _root;
    private EventSystem _events;
    private PointerEventData _pointer;
    private readonly List<RaycastResult> _hits = new(16);
    private bool _focused, _waitForRelease, _touching, _wasOpen;
    private int _mouseFrame = -1;
    private Vector2 _mousePoint, _touchPoint;
    private Vector2? _lastMousePosition;
    private double _releasedAt = double.NegativeInfinity;
    private bool IsTitle => _sceneType == SceneType.Title;

    private void Awake()
    {
        _uiFilter = HitsUi;
        _effect = GetComponent<UnderwaterClickEffect>();
        _root = transform as RectTransform;
        if (!_root || !_canvas || (IsTitle
            ? !_titleDisplay || !_bubblePopController || _titleDisplay == _canvas
            : !_resultManager))
        {
            Debug.LogWarning("水中演出の入力参照が不足しています。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (IsTitle && _bubblePopController)
            _bubblePopController.BackgroundPressed += QueueMouse;
        OnApplicationFocus(Application.isFocused);
    }

    private void OnDisable()
    {
        if (IsTitle && _bubblePopController)
            _bubblePopController.BackgroundPressed -= QueueMouse;
        Close();
    }

    private void Close()
    {
        _mouseFrame = -1;
        _wasOpen = false;
        if (_effect) _effect.Clear();
        if (IsTitle && _seaweed) _seaweed.ClearReactions();
        if (IsTitle && _fish) _fish.ClearReactions();
        if (IsTitle && _canvas && _canvas != _titleDisplay) _canvas.enabled = false;
    }

    private void OnApplicationFocus(bool focused)
    {
        _focused = focused;
        _lastMousePosition = Mouse.current?.position.ReadValue();
        Close();
        _waitForRelease = AnyTouch() || Mouse.current?.leftButton.isPressed == true;
    }

    private static bool AnyTouch()
    {
        var screen = Touchscreen.current;
        if (screen == null) return false;
        foreach (var touch in screen.touches)
            if (touch.press.isPressed) return true;
        return false;
    }

    private bool CanPlay()
    {
        if (!_focused || !_effect || !_effect.isActiveAndEnabled || !_canvas ||
            BubbleSceneTransition.IsRunning || DiveSceneTransition.IsTransitioning) return false;
        if (IsTitle)
            return _titleDisplay && _titleDisplay.isActiveAndEnabled &&
                _bubblePopController && _bubblePopController.CanQueryBubbles;
        return _canvas.isActiveAndEnabled && _resultManager && _resultManager.CanPlayBackgroundFeedback;
    }

    private void QueueMouse(Vector2 point)
    {
        _mousePoint = point;
        _mouseFrame = Time.frameCount;
    }

    private void Update()
    {
        var mouse = Mouse.current;
        if (!IsTitle && mouse != null && mouse.leftButton.wasPressedThisFrame)
            QueueMouse(mouse.position.ReadValue());
    }

    private static bool Near(Vector2 a, Vector2 b)
    {
        float radius = 24f * Screen.height / 1080f;
        return (a - b).sqrMagnitude <= radius * radius;
    }

    // 通常泡のUpdateとUIイベントが完了した後に、同一フレームの候補を統合する。
    private void LateUpdate()
    {
        // 操作ロック中やタッチ中の移動を、解除後に持ち越さない。
        var mouse = IsTitle && _seaweed ? Mouse.current : null;
        Vector2? position = mouse?.position.ReadValue();
        bool moved = position.HasValue && _lastMousePosition.HasValue && position.Value != _lastMousePosition.Value;
        _lastMousePosition = position;

        bool mousePressed = _mouseFrame == Time.frameCount;
        _mouseFrame = -1;
        bool held = AnyTouch();
        var primary = Touchscreen.current?.primaryTouch;
        bool began = !_touching && primary != null && primary.press.wasPressedThisFrame;
        if (began) _touchPoint = primary.startPosition.ReadValue();
        if ((_touching || began) && !held) _releasedAt = Time.unscaledTimeAsDouble;
        _touching = held;

        if (!CanPlay())
        {
            if (_wasOpen || (IsTitle && _canvas && _canvas.enabled)) Close();
            _waitForRelease = held || Mouse.current?.leftButton.isPressed == true;
            return;
        }
        if (!_wasOpen)
        {
            if (IsTitle) _canvas.enabled = true;
            _wasOpen = true;
        }
        if (_waitForRelease)
        {
            _waitForRelease = held || Mouse.current?.leftButton.isPressed == true;
            return;
        }
        if (began)
        {
            TryPlay(_touchPoint, true);
            return;
        }

        if (held) return;
        if (mousePressed)
        {
            if (!IsCompatibilityMouse(_mousePoint)) TryPlay(_mousePoint, false);
            return;
        }

        if (!moved || mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame) return;
        Vector2 point = position.Value;
        if (IsCompatibilityMouse(point)) return;
        if (!TryGetBackgroundPoint(point, out var camera, out _) || _bubblePopController.IsBubbleAt(point))
        {
            _seaweed.ClearHover();
            return;
        }
        _seaweed.UpdateHover(camera, point, _fish, _uiFilter);
    }

    // Webでタップ直後に届く同じ位置の互換マウス入力だけを除外する。
    private bool IsCompatibilityMouse(Vector2 point) =>
        Time.unscaledTimeAsDouble - _releasedAt <= .1 && Near(point, _touchPoint);

    private bool TryGetBackgroundPoint(Vector2 point, out Camera camera, out Vector2 local)
    {
        camera = null;
        local = default;
        if (!float.IsFinite(point.x) || !float.IsFinite(point.y) ||
            point.x < 0 || point.y < 0 || point.x >= Screen.width || point.y >= Screen.height) return false;
        if (_canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            camera = _canvas.worldCamera;
            if (!camera || !camera.isActiveAndEnabled || !camera.pixelRect.Contains(point)) return false;
        }
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, point, camera, out local) &&
            _root.rect.Contains(local) && !HitsUi(point);
    }

    private void TryPlay(Vector2 point, bool touch)
    {
        if (!TryGetBackgroundPoint(point, out var camera, out var local)) return;

        // 互換マウスで既に同じ粒子が削除された場合も、空白とは扱わない。
        if (IsTitle && touch &&
            ((_bubblePopController.LastPopFrame == Time.frameCount &&
              Near(point, _bubblePopController.LastPopPoint)) || _bubblePopController.IsBubbleAt(point))) return;

        if (IsTitle && _seaweed)
            _seaweed.TryReact(camera, point, touch, _fish, _uiFilter);
        _effect.Play(local);
    }

    private bool HitsUi(Vector2 point)
    {
        // 表示専用の秒数・順位は背後まで押せる。ボタンと入力遮断用UIは従来どおり優先する。
        var current = EventSystem.current;
        if (!current || !current.isActiveAndEnabled) return true;
        if (current != _events)
        {
            _events = current;
            _pointer = new PointerEventData(current);
        }
        _pointer.Reset();
        _pointer.position = point;
        current.RaycastAll(_pointer, _hits);
        foreach (var hit in _hits)
            if (hit.module is GraphicRaycaster) return true;
        return false;
    }
}
