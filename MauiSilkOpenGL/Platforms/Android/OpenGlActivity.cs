#if ANDROID
using System;
using System.Diagnostics;
using Android.App;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Opengl;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;
using Java.Nio;
using AndroidActivity = Android.App.Activity;
using KhronosEglConfig = Javax.Microedition.Khronos.Egl.EGLConfig;
using KhronosGL10 = Javax.Microedition.Khronos.Opengles.IGL10;

namespace MauiSilkOpenGL.Platforms.Android;

[Activity(
    Label = "Easy 3D Labyrinth",
    Theme = "@android:style/Theme.DeviceDefault.NoActionBar",
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation,
    ScreenOrientation = ScreenOrientation.Unspecified)]
public class OpenGlActivity : AndroidActivity
{
    private readonly LabyrinthGame _game = new();
    private readonly SpaceDemoModel _space = new();
    private readonly LabyrinthSoundPlayer _soundPlayer = new();
    private GameSceneMode _sceneMode;
    private GLSurfaceView? _glSurfaceView;
    private LinearLayout? _headerLayout;
    private TextView? _objectiveLabel;
    private Handler? _controlHandler;
    private Java.Lang.Runnable? _controlTick;
    private readonly Stopwatch _controlClock = Stopwatch.StartNew();
    private double _lastControlTime;
    private MultiTouchControlsView? _multiTouchControls;
    private TouchControlAction _activeControls = TouchControlAction.None;
    private TouchControlAction _keyControls = TouchControlAction.None;
    private TouchControlAction _hatControls = TouchControlAction.None;
    private float _stickMove;
    private float _stickTurn;
    private float _stickStrafe;
    private readonly Dictionary<TouchControlAction, global::Android.Widget.Button> _controlButtons = new();
    private readonly Dictionary<int, TouchControlAction> _leftPointerActions = new();
    private readonly Dictionary<int, TouchControlAction> _rightPointerActions = new();
    private readonly HashSet<Keycode> _heldKeys = new();
    private int _lastLevel = -1;
    private int _lastCollected = -1;
    private bool _lastExitUnlocked;
    private float _lastTouchX;
    private float _lastTouchY;
    private float _lastPinchDistance;
    private bool _isPinching;

    [Flags]
    private enum TouchControlAction
    {
        None = 0,
        Forward = 1,
        Backward = 2,
        Left = 4,
        Right = 8,
        StrafeLeft = 16,
        StrafeRight = 32
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        LocalizationManager.Initialize();
        RequestWindowFeature(WindowFeatures.NoTitle);
        ActionBar?.Hide();
        _game.SoundRequested += _soundPlayer.Play;
        _soundPlayer.PlaybackFinished += _game.NotifySoundPlaybackFinished;
        var requestedMode = Intent?.GetIntExtra("sceneMode", (int)GameSceneMode.Labyrinth) ?? (int)GameSceneMode.Labyrinth;
        _sceneMode = Enum.IsDefined(typeof(GameSceneMode), requestedMode) ? (GameSceneMode)requestedMode : GameSceneMode.Labyrinth;
        _game.LevelCompleted += OnLevelCompleted;
        if (_sceneMode == GameSceneMode.Labyrinth)
        {
            _game.StartAtLevel(Intent?.GetIntExtra("startLevel", 1) ?? 1);
        }

        _glSurfaceView = new GLSurfaceView(this)
        {
            Focusable = true,
            FocusableInTouchMode = true
        };
        _glSurfaceView.SetEGLContextClientVersion(2);
        _glSurfaceView.SetRenderer(_sceneMode == GameSceneMode.SpaceDemo
            ? new SpaceDemoGlesRenderer(_space)
            : new LabyrinthGlesRenderer(_game));
        _glSurfaceView.RenderMode = Rendermode.Continuously;
        _glSurfaceView.Touch += OnSurfaceTouch;
        _glSurfaceView.RequestFocus();

        var rootLayout = new FrameLayout(this);
        rootLayout.AddView(_glSurfaceView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.MatchParent));
        var legacyShowOnScreenControls = Intent?.GetBooleanExtra("showOnScreenControls", true) ?? true;
        var requestedTouchControlMode = Intent?.GetIntExtra(
            "touchControlMode",
            legacyShowOnScreenControls ? (int)TouchControlMode.Buttons : (int)TouchControlMode.None)
            ?? (int)TouchControlMode.Buttons;
        var touchControlMode = Enum.IsDefined(typeof(TouchControlMode), requestedTouchControlMode)
            ? (TouchControlMode)requestedTouchControlMode
            : TouchControlMode.Buttons;

        // Compact header overlay (objective on left, compact close button on right)
        var basePadH = Dp(12);
        var basePadV = Dp(6);
        _headerLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal
        };
        _headerLayout.SetGravity(GravityFlags.CenterVertical);
        _headerLayout.SetPadding(basePadH, basePadV, basePadH, basePadV);
        _headerLayout.SetBackgroundColor(global::Android.Graphics.Color.Argb(165, 15, 23, 42));

        var textColumn = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical
        };

        if (_sceneMode == GameSceneMode.SpaceDemo)
        {
            var titleLabel = new TextView(this)
            {
                Text = LocalizationManager.GetString("StartSpaceDemo"),
                TextSize = 15,
                Typeface = Typeface.DefaultBold
            };
            titleLabel.SetSingleLine(true);
            titleLabel.SetTextColor(global::Android.Graphics.Color.White);
            textColumn.AddView(titleLabel);
        }

        _objectiveLabel = new TextView(this)
        {
            TextSize = _sceneMode == GameSceneMode.SpaceDemo ? 12 : 14,
            Typeface = _sceneMode == GameSceneMode.SpaceDemo ? Typeface.Default : Typeface.DefaultBold
        };
        _objectiveLabel.SetSingleLine(true);
        _objectiveLabel.SetTextColor(global::Android.Graphics.Color.Rgb(203, 213, 225));
        textColumn.AddView(_objectiveLabel);
        UpdateObjective();

        var textColumnParams = new LinearLayout.LayoutParams(
            0,
            ViewGroup.LayoutParams.WrapContent,
            1f)
        {
            RightMargin = Dp(10)
        };
        _headerLayout.AddView(textColumn, textColumnParams);

        // Compact Close button
        var closeBackground = new GradientDrawable();
        closeBackground.SetShape(ShapeType.Rectangle);
        closeBackground.SetCornerRadius(Dp(10));
        closeBackground.SetColor(global::Android.Graphics.Color.Argb(220, 220, 38, 38));

        var closeButton = new global::Android.Widget.Button(this)
        {
            Text = $"✕ {LocalizationManager.GetString("Close")}",
            TextSize = 12,
            Background = closeBackground,
            Focusable = false,
            FocusableInTouchMode = false
        };
        closeButton.SetTextColor(global::Android.Graphics.Color.White);
        closeButton.SetAllCaps(false);
        closeButton.SetMinimumWidth(0);
        closeButton.SetMinimumHeight(0);
        closeButton.SetMinWidth(0);
        closeButton.SetMinHeight(0);
        closeButton.SetPadding(Dp(12), 0, Dp(12), 0);
        closeButton.Click += (s, e) => Finish();

        var btnParams = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            Dp(34));
        _headerLayout.AddView(closeButton, btnParams);

        var headerParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Top
        };
        rootLayout.AddView(_headerLayout, headerParams);
        if (_sceneMode == GameSceneMode.Labyrinth && touchControlMode == TouchControlMode.MultiTouch)
            AddMultiTouchControls(rootLayout, basePadH, basePadV);
        else
            AddMovementControls(
                rootLayout,
                basePadH,
                basePadV,
                touchControlMode != TouchControlMode.None);
        SetupControlLoop();

        SetContentView(rootLayout);
    }

    private void AddMultiTouchControls(FrameLayout rootLayout, int headerBasePadH, int headerBasePadV)
    {
        _multiTouchControls = new MultiTouchControlsView(
            this,
            Dp(76),
            (move, strafe) =>
            {
                _stickMove = move;
                _stickStrafe = strafe;
            },
            deltaX => _game.Rotate(-deltaX * 0.3f))
        {
            ContentDescription = LocalizationManager.GetString("TouchDescription")
        };

        rootLayout.AddView(
            _multiTouchControls,
            1,
            new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.MatchParent));

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            rootLayout.SetOnApplyWindowInsetsListener(new SafeAreaInsetsListener((left, top, right, bottom) =>
            {
                _headerLayout?.SetPadding(headerBasePadH + left, headerBasePadV + top, headerBasePadH + right, headerBasePadV);
                _multiTouchControls?.SetSafeInsets(left, bottom);
            }));
        }
    }

    private void OnSurfaceTouch(object? sender, global::Android.Views.View.TouchEventArgs e)
    {
        if (_sceneMode != GameSceneMode.SpaceDemo)
            return;

        var motion = e.Event;
        if (motion == null)
            return;

        if (motion.Action == MotionEventActions.Down)
        {
            _lastTouchX = motion.GetX();
            _lastTouchY = motion.GetY();
            _isPinching = false;
        }
        else if (motion.Action == MotionEventActions.Pointer2Down)
        {
            _lastPinchDistance = GetTouchDistance(motion);
            _isPinching = true;
        }
        else if (motion.Action == MotionEventActions.Move)
        {
            if (motion.PointerCount > 1)
            {
                var distance = GetTouchDistance(motion);
                if (_lastPinchDistance > 0)
                    _space.Zoom(-((distance - _lastPinchDistance) * 0.025f));
                _lastPinchDistance = distance;
                _isPinching = true;
            }
            else if (!_isPinching)
            {
                var x = motion.GetX();
                var y = motion.GetY();
                _space.Rotate((_lastTouchX - x) * 0.3f, (y - _lastTouchY) * 0.3f);
                _lastTouchX = x;
                _lastTouchY = y;
            }
        }
        else if (motion.Action == MotionEventActions.Up ||
                 motion.Action == MotionEventActions.Pointer1Up ||
                 motion.Action == MotionEventActions.Pointer2Up)
        {
            _isPinching = false;
            _lastPinchDistance = 0;
        }

        e.Handled = true;
    }

    private static float GetTouchDistance(MotionEvent motion)
    {
        var dx = motion.GetX(0) - motion.GetX(1);
        var dy = motion.GetY(0) - motion.GetY(1);
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private void AddMovementControls(
        FrameLayout rootLayout,
        int headerBasePadH,
        int headerBasePadV,
        bool showOnScreenControls)
    {
        var buttonSize = Dp(62);
        var gap = Dp(4);
        var sideMargin = Dp(14);
        var bottomMargin = Dp(14);

        // Left thumb cluster (bottom-left): Forward above Backward
        var leftCluster = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            Visibility = showOnScreenControls ? ViewStates.Visible : ViewStates.Gone
        };
        var forwardButton = CreateHoldButton("\u25B2", TouchControlAction.Forward);
        var backwardButton = CreateHoldButton("\u25BC", TouchControlAction.Backward);
        leftCluster.AddView(
            forwardButton,
            new LinearLayout.LayoutParams(buttonSize, buttonSize) { BottomMargin = gap });
        leftCluster.AddView(
            backwardButton,
            new LinearLayout.LayoutParams(buttonSize, buttonSize));
        AttachSlideTouchHandler(
            leftCluster,
            _leftPointerActions,
            (forwardButton, TouchControlAction.Forward),
            (backwardButton, TouchControlAction.Backward));

        var leftParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom | GravityFlags.Left,
            LeftMargin = sideMargin,
            BottomMargin = bottomMargin
        };
        rootLayout.AddView(leftCluster, leftParams);

        // Right thumb cluster (bottom-right): Turn Left beside Turn Right
        var rightCluster = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            Visibility = showOnScreenControls ? ViewStates.Visible : ViewStates.Gone
        };
        var leftButton = CreateHoldButton("\u25C0", TouchControlAction.Left);
        var rightButton = CreateHoldButton("\u25B6", TouchControlAction.Right);
        rightCluster.AddView(
            leftButton,
            new LinearLayout.LayoutParams(buttonSize, buttonSize) { RightMargin = gap });
        rightCluster.AddView(
            rightButton,
            new LinearLayout.LayoutParams(buttonSize, buttonSize));
        AttachSlideTouchHandler(
            rightCluster,
            _rightPointerActions,
            (leftButton, TouchControlAction.Left),
            (rightButton, TouchControlAction.Right));

        var rightParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom | GravityFlags.Right,
            RightMargin = sideMargin,
            BottomMargin = bottomMargin
        };
        rootLayout.AddView(rightCluster, rightParams);

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            rootLayout.SetOnApplyWindowInsetsListener(new SafeAreaInsetsListener((left, top, right, bottom) =>
            {
                _headerLayout?.SetPadding(headerBasePadH + left, headerBasePadV + top, headerBasePadH + right, headerBasePadV);

                leftParams.LeftMargin = sideMargin + left;
                leftParams.BottomMargin = bottomMargin + bottom;
                leftCluster.LayoutParameters = leftParams;

                rightParams.RightMargin = sideMargin + right;
                rightParams.BottomMargin = bottomMargin + bottom;
                rightCluster.LayoutParameters = rightParams;
            }));
        }
    }

    private void AttachSlideTouchHandler(
        LinearLayout cluster,
        Dictionary<int, TouchControlAction> pointerActions,
        params (global::Android.Widget.Button Button, TouchControlAction Action)[] buttons)
    {
        var isVertical = cluster.Orientation == Orientation.Vertical;
        cluster.Touch += (_, e) =>
        {
            var motion = e.Event;
            if (motion == null)
                return;

            switch (motion.ActionMasked)
            {
                case MotionEventActions.Down:
                case MotionEventActions.PointerDown:
                {
                    var index = motion.ActionIndex;
                    var pointerId = motion.GetPointerId(index);
                    var hit = HitTestClusterButton(motion.GetX(index), motion.GetY(index), isVertical, buttons);
                    if (hit != TouchControlAction.None)
                        pointerActions[pointerId] = hit;
                    break;
                }
                case MotionEventActions.Move:
                {
                    for (var i = 0; i < motion.PointerCount; i++)
                    {
                        var pointerId = motion.GetPointerId(i);
                        var hit = HitTestClusterButton(motion.GetX(i), motion.GetY(i), isVertical, buttons);
                        if (hit != TouchControlAction.None)
                            pointerActions[pointerId] = hit;
                        else
                            pointerActions.Remove(pointerId);
                    }
                    break;
                }
                case MotionEventActions.Up:
                case MotionEventActions.PointerUp:
                {
                    var pointerId = motion.GetPointerId(motion.ActionIndex);
                    pointerActions.Remove(pointerId);
                    break;
                }
                case MotionEventActions.Cancel:
                {
                    pointerActions.Clear();
                    break;
                }
            }

            UpdateActiveControls();
            e.Handled = true;
        };
    }

    private static TouchControlAction HitTestClusterButton(
        float x,
        float y,
        bool isVertical,
        (global::Android.Widget.Button Button, TouchControlAction Action)[] buttons)
    {
        if (buttons.Length == 0)
            return TouchControlAction.None;

        var first = buttons[0].Button;
        var last = buttons[^1].Button;
        var boundsLeft = first.Left;
        var boundsTop = first.Top;
        var boundsRight = last.Right;
        var boundsBottom = last.Bottom;

        if (x < boundsLeft || x > boundsRight || y < boundsTop || y > boundsBottom)
            return TouchControlAction.None;

        // Assign coordinates (including the narrow gap between buttons) to the nearest button
        var bestAction = TouchControlAction.None;
        var bestDistance = float.MaxValue;
        foreach (var (button, action) in buttons)
        {
            var center = isVertical
                ? (button.Top + button.Bottom) * 0.5f
                : (button.Left + button.Right) * 0.5f;
            var distance = MathF.Abs((isVertical ? y : x) - center);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestAction = action;
            }
        }

        return bestAction;
    }

    private void UpdateActiveControls()
    {
        var next = TouchControlAction.None;
        foreach (var action in _leftPointerActions.Values)
            next |= action;
        foreach (var action in _rightPointerActions.Values)
            next |= action;

        var changed = next ^ _activeControls;
        _activeControls = next;
        if (changed == TouchControlAction.None)
            return;

        foreach (var (action, button) in _controlButtons)
        {
            if ((changed & action) != 0)
                button.Background = CreateButtonBackground(pressed: (next & action) != 0);
        }
    }

    private global::Android.Widget.Button CreateHoldButton(string label, TouchControlAction action)
    {
        var button = new global::Android.Widget.Button(this)
        {
            Text = label,
            TextSize = 24,
            Background = CreateButtonBackground(pressed: false),
            Clickable = false,
            Focusable = false
        };
        button.SetTextColor(global::Android.Graphics.Color.Argb(255, 207, 250, 254));
        button.SetPadding(0, 0, 0, 0);
        button.SetAllCaps(false);
        button.Typeface = Typeface.DefaultBold;
        button.SetShadowLayer(
            Dp(4),
            0,
            0,
            global::Android.Graphics.Color.Argb(150, 34, 211, 238));
        button.Elevation = Dp(6);

        _controlButtons[action] = button;
        return button;
    }

    private GradientDrawable CreateButtonBackground(bool pressed)
    {
        var drawable = new GradientDrawable();
        drawable.SetShape(ShapeType.Rectangle);
        drawable.SetCornerRadius(Dp(18));
        drawable.SetColor(pressed
            ? global::Android.Graphics.Color.Argb(225, 8, 95, 120)
            : global::Android.Graphics.Color.Argb(205, 7, 20, 34));
        drawable.SetStroke(
            Dp(2),
            pressed
                ? global::Android.Graphics.Color.Argb(245, 94, 234, 212)
                : global::Android.Graphics.Color.Argb(220, 34, 211, 238));
        return drawable;
    }

    private void SetupControlLoop()
    {
        _controlHandler = new Handler(Looper.MainLooper!);
        _controlTick = new Java.Lang.Runnable(() =>
        {
            ApplyActiveControls();
            _controlHandler?.PostDelayed(_controlTick!, 33);
        });
    }

    private void ApplyActiveControls()
    {
        var now = _controlClock.Elapsed.TotalSeconds;
        var dt = (float)Math.Clamp(now - _lastControlTime, 0.0, 0.1);
        _lastControlTime = now;

        if (dt <= 0f)
            return;

        var discrete = _activeControls | _keyControls | _hatControls;
        var moveInput = Math.Clamp(
            ((discrete & TouchControlAction.Forward) != 0 ? 1f : 0f) -
            ((discrete & TouchControlAction.Backward) != 0 ? 1f : 0f) +
            _stickMove, -1f, 1f);
        var turnInput = Math.Clamp(
            ((discrete & TouchControlAction.Right) != 0 ? 1f : 0f) -
            ((discrete & TouchControlAction.Left) != 0 ? 1f : 0f) +
            _stickTurn, -1f, 1f);
        var strafeInput = Math.Clamp(
            ((discrete & TouchControlAction.StrafeRight) != 0 ? 1f : 0f) -
            ((discrete & TouchControlAction.StrafeLeft) != 0 ? 1f : 0f) +
            _stickStrafe, -1f, 1f);

        if (moveInput == 0f && turnInput == 0f && strafeInput == 0f)
            return;

        if (_sceneMode == GameSceneMode.SpaceDemo)
        {
            const float tiltSpeed = 55f;
            const float turnSpeed = 75f;
            const float zoomSpeed = 16f;
            if (moveInput != 0f || turnInput != 0f)
                _space.Rotate(turnSpeed * turnInput * dt, -tiltSpeed * moveInput * dt);
            if (strafeInput != 0f)
                _space.Zoom(zoomSpeed * strafeInput * dt);
            return;
        }

        const float moveSpeed = 1.15f;
        const float rotateSpeed = 95f;
        if (moveInput != 0f) _game.MoveForward(moveSpeed * moveInput * dt);
        if (turnInput != 0f) _game.Rotate(-rotateSpeed * turnInput * dt);
        if (strafeInput != 0f) _game.MoveSideways(moveSpeed * strafeInput * dt);

        if (_game.Level != _lastLevel || _game.Collected != _lastCollected || _game.ExitUnlocked != _lastExitUnlocked)
            UpdateObjective();
    }

    public override bool OnKeyDown([GeneratedEnum] Keycode keyCode, KeyEvent? e)
    {
        if (keyCode == Keycode.Escape || keyCode == Keycode.ButtonB)
        {
            Finish();
            return true;
        }

        var action = MapKeyToAction(keyCode);
        if (action == TouchControlAction.None)
            return base.OnKeyDown(keyCode, e);

        if (e == null || e.RepeatCount == 0)
        {
            _heldKeys.Add(keyCode);
            RebuildKeyControls();
        }
        return true;
    }

    public override bool OnKeyUp([GeneratedEnum] Keycode keyCode, KeyEvent? e)
    {
        var action = MapKeyToAction(keyCode);
        if (action == TouchControlAction.None)
            return base.OnKeyUp(keyCode, e);

        if (_heldKeys.Remove(keyCode))
            RebuildKeyControls();
        return true;
    }

    public override bool OnGenericMotionEvent(MotionEvent? e)
    {
        if (e == null || (e.Source & InputSourceType.Joystick) == 0 || e.Action != MotionEventActions.Move)
            return base.OnGenericMotionEvent(e);

        var leftX = ApplyDeadzone(e.GetAxisValue(Axis.X));
        var leftY = ApplyDeadzone(e.GetAxisValue(Axis.Y));
        var rightX = ApplyDeadzone(e.GetAxisValue(Axis.Z));

        _stickMove = -leftY;
        _stickTurn = Math.Clamp(leftX + rightX, -1f, 1f);

        var leftTrigger = Math.Max(e.GetAxisValue(Axis.Ltrigger), e.GetAxisValue(Axis.Brake));
        var rightTrigger = Math.Max(e.GetAxisValue(Axis.Rtrigger), e.GetAxisValue(Axis.Gas));
        _stickStrafe = Math.Clamp(ApplyDeadzone(rightTrigger, 0.1f) - ApplyDeadzone(leftTrigger, 0.1f), -1f, 1f);

        var hatX = e.GetAxisValue(Axis.HatX);
        var hatY = e.GetAxisValue(Axis.HatY);
        var hat = TouchControlAction.None;
        if (hatY < -0.5f) hat |= TouchControlAction.Forward;
        if (hatY > 0.5f) hat |= TouchControlAction.Backward;
        if (hatX < -0.5f) hat |= TouchControlAction.Left;
        if (hatX > 0.5f) hat |= TouchControlAction.Right;
        _hatControls = hat;

        return true;
    }

    private static TouchControlAction MapKeyToAction(Keycode keyCode) => keyCode switch
    {
        Keycode.W or Keycode.DpadUp => TouchControlAction.Forward,
        Keycode.S or Keycode.DpadDown => TouchControlAction.Backward,
        Keycode.A or Keycode.DpadLeft => TouchControlAction.Left,
        Keycode.D or Keycode.DpadRight => TouchControlAction.Right,
        Keycode.Q or Keycode.ButtonL1 => TouchControlAction.StrafeLeft,
        Keycode.E or Keycode.ButtonR1 => TouchControlAction.StrafeRight,
        _ => TouchControlAction.None
    };

    private void RebuildKeyControls()
    {
        var next = TouchControlAction.None;
        foreach (var key in _heldKeys)
            next |= MapKeyToAction(key);
        _keyControls = next;
    }

    private static float ApplyDeadzone(float value, float deadzone = 0.18f)
    {
        var abs = MathF.Abs(value);
        if (abs <= deadzone)
            return 0f;
        var scaled = (abs - deadzone) / (1f - deadzone);
        return MathF.CopySign(Math.Clamp(scaled, 0f, 1f), value);
    }

    private void ResetControls()
    {
        _multiTouchControls?.Reset();
        _leftPointerActions.Clear();
        _rightPointerActions.Clear();
        _heldKeys.Clear();
        _activeControls = TouchControlAction.None;
        _keyControls = TouchControlAction.None;
        _hatControls = TouchControlAction.None;
        _stickMove = 0f;
        _stickTurn = 0f;
        _stickStrafe = 0f;
        foreach (var button in _controlButtons.Values)
            button.Background = CreateButtonBackground(pressed: false);
    }

    private int Dp(float value) =>
        (int)MathF.Round(TypedValue.ApplyDimension(ComplexUnitType.Dip, value, Resources?.DisplayMetrics));

    private sealed class SafeAreaInsetsListener : Java.Lang.Object, global::Android.Views.View.IOnApplyWindowInsetsListener
    {
        private readonly Action<int, int, int, int> _onInsets;

        public SafeAreaInsetsListener(Action<int, int, int, int> onInsets)
        {
            _onInsets = onInsets;
        }

        public WindowInsets OnApplyWindowInsets(global::Android.Views.View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var safe = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                _onInsets(safe.Left, safe.Top, safe.Right, safe.Bottom);
            }
            return insets;
        }
    }

    private void UpdateObjective()
    {
        if (_objectiveLabel == null)
            return;

        if (_sceneMode == GameSceneMode.SpaceDemo)
        {
            _objectiveLabel.Text = LocalizationManager.GetString("EnterpriseInOrbit");
            return;
        }

        _lastLevel = _game.Level;
        _lastCollected = _game.Collected;
        _lastExitUnlocked = _game.ExitUnlocked;
        var objective = _game.ExitUnlocked
            ? LocalizationManager.GetString("ExitUnlocked")
            : LocalizationManager.GetString("CollectDiamonds");
        _objectiveLabel.Text = LocalizationManager.GetString(
            "LevelFormat",
            _lastLevel,
            _lastCollected,
            _game.DiamondGoal,
            objective);
    }

    private static void OnLevelCompleted(int nextLevel) =>
        GameProgressStore.SaveLevel(nextLevel);

    protected override void OnResume()
    {
        base.OnResume();
        _glSurfaceView?.OnResume();
        _lastControlTime = _controlClock.Elapsed.TotalSeconds;
        if (_controlTick != null)
            _controlHandler?.Post(_controlTick);
    }

    protected override void OnPause()
    {
        if (_controlTick != null)
            _controlHandler?.RemoveCallbacks(_controlTick);
        ResetControls();
        _glSurfaceView?.OnPause();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _game.LevelCompleted -= OnLevelCompleted;
        _game.SoundRequested -= _soundPlayer.Play;
        _soundPlayer.PlaybackFinished -= _game.NotifySoundPlaybackFinished;
        _soundPlayer.Dispose();
        base.OnDestroy();
    }
}

public class CubeRenderer : Java.Lang.Object, GLSurfaceView.IRenderer
{
    private int _program;
    private int _uMvpMatrixLoc;
    private int _aPositionLoc;
    private int _aColorLoc;

    private FloatBuffer? _vertexBuffer;
    private FloatBuffer? _colorBuffer;
    private ByteBuffer? _indexBuffer;

    private readonly float[] _vpMatrix = new float[16];
    private readonly float[] _projectionMatrix = new float[16];
    private readonly float[] _viewMatrix = new float[16];
    private readonly float[] _rotationMatrixX = new float[16];
    private readonly float[] _rotationMatrixY = new float[16];
    private readonly float[] _modelMatrix = new float[16];
    private readonly float[] _mvpMatrix = new float[16];

    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    // 8 vertices for 3D Cube (X, Y, Z)
    private readonly float[] _vertices = {
        -0.5f, -0.5f,  0.5f,
         0.5f, -0.5f,  0.5f,
         0.5f,  0.5f,  0.5f,
        -0.5f,  0.5f,  0.5f,
        -0.5f, -0.5f, -0.5f,
         0.5f, -0.5f, -0.5f,
         0.5f,  0.5f, -0.5f,
        -0.5f,  0.5f, -0.5f
    };

    // Vibrant RGB Colors for 8 vertices
    private readonly float[] _colors = {
        1.0f, 0.2f, 0.2f, // Red
        0.2f, 1.0f, 0.2f, // Green
        0.2f, 0.4f, 1.0f, // Blue
        1.0f, 1.0f, 0.2f, // Yellow
        1.0f, 0.2f, 1.0f, // Magenta
        0.2f, 1.0f, 1.0f, // Cyan
        1.0f, 0.6f, 0.2f, // Orange
        0.9f, 0.9f, 0.9f  // White
    };

    // 12 triangles (36 indices) for 6 cube faces
    private readonly byte[] _indices = {
        0, 1, 2,  2, 3, 0, // Front
        1, 5, 6,  6, 2, 1, // Right
        5, 4, 7,  7, 6, 5, // Back
        4, 0, 3,  3, 7, 4, // Left
        3, 2, 6,  6, 7, 3, // Top
        4, 5, 1,  1, 0, 4  // Bottom
    };

    public void OnSurfaceCreated(KhronosGL10? gl, KhronosEglConfig? config)
    {
        GLES20.GlEnable(GLES20.GlDepthTest);
        GLES20.GlClearColor(0.10f, 0.12f, 0.16f, 1.0f);

        // Vertex buffer
        ByteBuffer vbb = ByteBuffer.AllocateDirect(_vertices.Length * 4);
        vbb.Order(ByteOrder.NativeOrder());
        _vertexBuffer = vbb.AsFloatBuffer();
        _vertexBuffer.Put(_vertices);
        _vertexBuffer.Position(0);

        // Color buffer
        ByteBuffer cbb = ByteBuffer.AllocateDirect(_colors.Length * 4);
        cbb.Order(ByteOrder.NativeOrder());
        _colorBuffer = cbb.AsFloatBuffer();
        _colorBuffer.Put(_colors);
        _colorBuffer.Position(0);

        // Index buffer
        _indexBuffer = ByteBuffer.AllocateDirect(_indices.Length);
        _indexBuffer.Put(_indices);
        _indexBuffer.Position(0);

        // Compile shaders
        string vertexShaderCode = @"
uniform mat4 uMVPMatrix;
attribute vec4 aPosition;
attribute vec4 aColor;
varying vec4 vColor;

void main() {
    gl_Position = uMVPMatrix * aPosition;
    vColor = aColor;
}";

        string fragmentShaderCode = @"
precision mediump float;
varying vec4 vColor;

void main() {
    gl_FragColor = vColor;
}";

        int vertexShader = LoadShader(GLES20.GlVertexShader, vertexShaderCode);
        int fragmentShader = LoadShader(GLES20.GlFragmentShader, fragmentShaderCode);

        _program = GLES20.GlCreateProgram();
        GLES20.GlAttachShader(_program, vertexShader);
        GLES20.GlAttachShader(_program, fragmentShader);
        GLES20.GlLinkProgram(_program);

        _uMvpMatrixLoc = GLES20.GlGetUniformLocation(_program, "uMVPMatrix");
        _aPositionLoc = GLES20.GlGetAttribLocation(_program, "aPosition");
        _aColorLoc = GLES20.GlGetAttribLocation(_program, "aColor");
    }

    public void OnSurfaceChanged(KhronosGL10? gl, int width, int height)
    {
        GLES20.GlViewport(0, 0, width, height);

        float ratio = (float)width / (height > 0 ? height : 1);
        global::Android.Opengl.Matrix.FrustumM(_projectionMatrix, 0, -ratio, ratio, -1, 1, 1.5f, 50.0f);
    }

    public void OnDrawFrame(KhronosGL10? gl)
    {
        GLES20.GlClear(GLES20.GlColorBufferBit | GLES20.GlDepthBufferBit);

        GLES20.GlUseProgram(_program);

        // Set eye position
        global::Android.Opengl.Matrix.SetLookAtM(_viewMatrix, 0, 0, 1.2f, 3.2f, 0f, 0f, 0f, 0f, 1.0f, 0.0f);
        global::Android.Opengl.Matrix.MultiplyMM(_vpMatrix, 0, _projectionMatrix, 0, _viewMatrix, 0);

        // Continuous rotation
        float time = (float)_stopwatch.Elapsed.TotalSeconds;
        float angleX = time * 45.0f;
        float angleY = time * 65.0f;

        global::Android.Opengl.Matrix.SetRotateM(_rotationMatrixX, 0, angleX, 1.0f, 0.0f, 0.0f);
        global::Android.Opengl.Matrix.SetRotateM(_rotationMatrixY, 0, angleY, 0.0f, 1.0f, 0.0f);
        global::Android.Opengl.Matrix.MultiplyMM(_modelMatrix, 0, _rotationMatrixX, 0, _rotationMatrixY, 0);

        // Combine MVP
        global::Android.Opengl.Matrix.MultiplyMM(_mvpMatrix, 0, _vpMatrix, 0, _modelMatrix, 0);
        GLES20.GlUniformMatrix4fv(_uMvpMatrixLoc, 1, false, _mvpMatrix, 0);

        // Pass position
        GLES20.GlEnableVertexAttribArray(_aPositionLoc);
        GLES20.GlVertexAttribPointer(_aPositionLoc, 3, GLES20.GlFloat, false, 0, _vertexBuffer);

        // Pass color
        GLES20.GlEnableVertexAttribArray(_aColorLoc);
        GLES20.GlVertexAttribPointer(_aColorLoc, 3, GLES20.GlFloat, false, 0, _colorBuffer);

        // Draw indexed cube
        GLES20.GlDrawElements(GLES20.GlTriangles, 36, GLES20.GlUnsignedByte, _indexBuffer);

        GLES20.GlDisableVertexAttribArray(_aPositionLoc);
        GLES20.GlDisableVertexAttribArray(_aColorLoc);
    }

    private static int LoadShader(int type, string shaderCode)
    {
        int shader = GLES20.GlCreateShader(type);
        GLES20.GlShaderSource(shader, shaderCode);
        GLES20.GlCompileShader(shader);
        return shader;
    }
}
#endif
