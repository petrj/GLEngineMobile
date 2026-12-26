#if ANDROID
using Android.Content;
using Android.Graphics;
using Android.Views;
using AndroidColor = Android.Graphics.Color;
using AndroidPaint = Android.Graphics.Paint;
using AndroidView = Android.Views.View;

namespace MauiSilkOpenGL.Platforms.Android;

internal sealed class MultiTouchControlsView : AndroidView
{
    private enum PointerMode
    {
        Movement,
        Look
    }

    private readonly float _radius;
    private readonly Action<float, float> _movementChanged;
    private readonly Action<float> _turn;
    private readonly AndroidPaint _basePaint = new(PaintFlags.AntiAlias);
    private readonly AndroidPaint _stickPaint = new(PaintFlags.AntiAlias);
    private readonly Dictionary<int, PointerMode> _pointers = new();
    private readonly Dictionary<int, float> _lastLookX = new();
    private int? _movementPointerId;
    private float _movementOriginX;
    private float _movementOriginY;
    private float _movementX;
    private float _movementY;
    private int _safeLeft;
    private int _safeBottom;

    public MultiTouchControlsView(
        Context context,
        float radius,
        Action<float, float> movementChanged,
        Action<float> turn) : base(context)
    {
        _radius = radius;
        _movementChanged = movementChanged;
        _turn = turn;
        _basePaint.SetStyle(AndroidPaint.Style.Stroke);
        _basePaint.StrokeWidth = context.Resources?.DisplayMetrics?.Density * 2 ?? 2;
        _basePaint.Color = AndroidColor.Argb(145, 34, 211, 238);
        _stickPaint.SetStyle(AndroidPaint.Style.Fill);
        _stickPaint.Color = AndroidColor.Argb(175, 8, 95, 120);
        ImportantForAccessibility = ImportantForAccessibility.Yes;
    }

    public void SetSafeInsets(int left, int bottom)
    {
        _safeLeft = left;
        _safeBottom = bottom;
        Invalidate();
    }

    public void Reset() => ResetPointers();

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);

        var idleCenterX = GetIdleCenterX();
        var idleCenterY = GetIdleCenterY();
        var centerX = _movementPointerId.HasValue ? _movementOriginX : idleCenterX;
        var centerY = _movementPointerId.HasValue ? _movementOriginY : idleCenterY;
        canvas.DrawCircle(centerX, centerY, _radius, _basePaint);

        var knobX = centerX + _movementX * _radius;
        var knobY = centerY + _movementY * _radius;
        canvas.DrawCircle(knobX, knobY, _radius * 0.42f, _stickPaint);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null)
            return false;

        var action = e.ActionMasked;
        switch (action)
        {
            case MotionEventActions.Down:
            case MotionEventActions.PointerDown:
            {
                var index = e.ActionIndex;
                if (TryStartPointer(e.GetPointerId(index), e.GetX(index), e.GetY(index)))
                {
                    Invalidate();
                    return true;
                }

                return _pointers.Count > 0;
            }
            case MotionEventActions.Move:
                for (var index = 0; index < e.PointerCount; index++)
                    UpdatePointer(e.GetPointerId(index), e.GetX(index), e.GetY(index));
                Invalidate();
                return _pointers.Count > 0;
            case MotionEventActions.Up:
            case MotionEventActions.PointerUp:
                EndPointer(e.GetPointerId(e.ActionIndex));
                Invalidate();
                return _pointers.Count > 0 || action == MotionEventActions.Up;
            case MotionEventActions.Cancel:
                ResetPointers();
                Invalidate();
                return true;
            default:
                return _pointers.Count > 0;
        }
    }

    private bool TryStartPointer(int pointerId, float x, float y)
    {
        if (y < Height * 0.38f)
            return false;

        if (x < Width * 0.48f)
        {
            if (_movementPointerId.HasValue)
                return false;

            var fixedLandscapePosition = Width > Height;
            var originX = fixedLandscapePosition ? GetIdleCenterX() : x;
            var originY = fixedLandscapePosition ? GetIdleCenterY() : y;
            var dx = x - originX;
            var dy = y - originY;
            if (fixedLandscapePosition && dx * dx + dy * dy > _radius * _radius)
                return false;

            _movementPointerId = pointerId;
            _movementOriginX = originX;
            _movementOriginY = originY;
            _pointers[pointerId] = PointerMode.Movement;
            UpdateMovement(x, y);
            return true;
        }

        _pointers[pointerId] = PointerMode.Look;
        _lastLookX[pointerId] = x;
        return true;
    }

    private void UpdatePointer(int pointerId, float x, float y)
    {
        if (!_pointers.TryGetValue(pointerId, out var mode))
            return;

        if (mode == PointerMode.Movement)
        {
            UpdateMovement(x, y);
            return;
        }

        var previousX = _lastLookX[pointerId];
        _lastLookX[pointerId] = x;
        _turn(x - previousX);
    }

    private void UpdateMovement(float x, float y)
    {
        var offsetX = (x - _movementOriginX) / _radius;
        var offsetY = (y - _movementOriginY) / _radius;
        var magnitude = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
        if (magnitude > 1f)
        {
            offsetX /= magnitude;
            offsetY /= magnitude;
            magnitude = 1f;
        }

        const float deadzone = 0.12f;
        if (magnitude <= deadzone)
        {
            _movementX = 0f;
            _movementY = 0f;
        }
        else
        {
            var scale = (magnitude - deadzone) / ((1f - deadzone) * magnitude);
            _movementX = offsetX * scale;
            _movementY = offsetY * scale;
        }

        _movementChanged(-_movementY, -_movementX);
    }

    private float GetIdleCenterX() =>
        _safeLeft + (Width > Height ? _radius * 1.2f : Width * 0.2f);

    private float GetIdleCenterY() =>
        Height - _safeBottom - _radius * (Width > Height ? 1.2f : 1.25f);

    private void EndPointer(int pointerId)
    {
        if (!_pointers.Remove(pointerId, out var mode))
            return;

        if (mode == PointerMode.Movement)
        {
            _movementPointerId = null;
            _movementX = 0f;
            _movementY = 0f;
            _movementChanged(0f, 0f);
        }

        _lastLookX.Remove(pointerId);
    }

    private void ResetPointers()
    {
        _pointers.Clear();
        _lastLookX.Clear();
        _movementPointerId = null;
        _movementX = 0f;
        _movementY = 0f;
        _movementChanged(0f, 0f);
    }
}
#endif
