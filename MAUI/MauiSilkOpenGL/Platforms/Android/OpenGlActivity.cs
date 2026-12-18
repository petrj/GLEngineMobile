#if ANDROID
using System;
using System.Diagnostics;
using Android.App;
using Android.Content.PM;
using Android.Graphics;
using Android.Opengl;
using Android.OS;
using Android.Views;
using Android.Widget;
using Java.Nio;
using AndroidActivity = Android.App.Activity;
using KhronosEglConfig = Javax.Microedition.Khronos.Egl.EGLConfig;
using KhronosGL10 = Javax.Microedition.Khronos.Opengles.IGL10;

namespace MauiSilkOpenGL.Platforms.Android;

[Activity(
    Label = "Native OpenGL Viewport",
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation,
    ScreenOrientation = ScreenOrientation.Unspecified)]
public class OpenGlActivity : AndroidActivity
{
    private readonly LabyrinthGame _game = new();
    private readonly SpaceDemoModel _space = new();
    private GameSceneMode _sceneMode;
    private GLSurfaceView? _glSurfaceView;
    private TextView? _objectiveLabel;
    private float _lastTouchX;
    private float _lastTouchY;
    private float _lastPinchDistance;
    private bool _isPinching;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var requestedMode = Intent?.GetIntExtra("sceneMode", (int)GameSceneMode.Labyrinth) ?? (int)GameSceneMode.Labyrinth;
        _sceneMode = Enum.IsDefined(typeof(GameSceneMode), requestedMode) ? (GameSceneMode)requestedMode : GameSceneMode.Labyrinth;

        _glSurfaceView = new GLSurfaceView(this);
        _glSurfaceView.SetEGLContextClientVersion(2);
        _glSurfaceView.SetRenderer(_sceneMode == GameSceneMode.SpaceDemo
            ? new SpaceDemoGlesRenderer(_space)
            : new LabyrinthGlesRenderer(_game));
        _glSurfaceView.RenderMode = Rendermode.Continuously;
        _glSurfaceView.Touch += OnSurfaceTouch;

        var rootLayout = new FrameLayout(this);
        rootLayout.AddView(_glSurfaceView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.MatchParent));

        // Header overlay
        var headerLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical
        };
        headerLayout.SetPadding(40, 60, 40, 30);
        headerLayout.SetBackgroundColor(global::Android.Graphics.Color.Argb(180, 15, 23, 42)); // Slate dark with opacity

        var titleLabel = new TextView(this)
        {
            Text = _sceneMode == GameSceneMode.SpaceDemo ? "SpaceDemo" : "Easy 3D Labyrinth",
            TextSize = 20,
            Typeface = Typeface.DefaultBold
        };
        titleLabel.SetTextColor(global::Android.Graphics.Color.White);
        headerLayout.AddView(titleLabel);

        var subtitleLabel = new TextView(this)
        {
            Text = _sceneMode == GameSceneMode.SpaceDemo
                ? "Earth, Moon, Enterprise and Borg cube"
                : "Collect every diamond to unlock the exit",
            TextSize = 13
        };
        subtitleLabel.SetTextColor(global::Android.Graphics.Color.Rgb(148, 163, 184));
        headerLayout.AddView(subtitleLabel);
        _objectiveLabel = new TextView(this)
        {
            TextSize = 14,
            Typeface = Typeface.DefaultBold
        };
        _objectiveLabel.SetTextColor(global::Android.Graphics.Color.White);
        headerLayout.AddView(_objectiveLabel);
        UpdateObjective();

        // Close / Return to MAUI button
        var closeButton = new global::Android.Widget.Button(this)
        {
            Text = "✕ Close & Return to MAUI",
            TextSize = 14
        };
        closeButton.SetBackgroundColor(global::Android.Graphics.Color.Rgb(220, 38, 38)); // Red
        closeButton.SetTextColor(global::Android.Graphics.Color.White);
        closeButton.Click += (s, e) => Finish();

        var btnParams = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = 20
        };
        headerLayout.AddView(closeButton, btnParams);

        var headerParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Top
        };
        rootLayout.AddView(headerLayout, headerParams);
        AddMovementControls(rootLayout);

        SetContentView(rootLayout);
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

    private void AddMovementControls(FrameLayout rootLayout)
    {
        var controls = new LinearLayout(this) { Orientation = Orientation.Vertical };
        controls.SetPadding(20, 12, 20, 24);
        controls.SetBackgroundColor(global::Android.Graphics.Color.Argb(160, 15, 23, 42));
        if (_sceneMode == GameSceneMode.SpaceDemo)
        {
            AddButtonRow(controls,
                ("Tilt up", () => _space.Rotate(0, -6f)),
                ("Zoom in", () => _space.Zoom(-2f)),
                ("Tilt down", () => _space.Rotate(0, 6f)));
            AddButtonRow(controls,
                ("Turn left", () => _space.Rotate(-8f, 0)),
                ("Zoom out", () => _space.Zoom(2f)),
                ("Turn right", () => _space.Rotate(8f, 0)));
        }
        else
        {
            AddButtonRow(controls,
                ("Turn left", () => _game.Rotate(12f)),
                ("Forward", () => _game.MoveForward(0.18f)),
                ("Turn right", () => _game.Rotate(-12f)));
            AddButtonRow(controls,
                ("Strafe left", () => _game.MoveSideways(-0.18f)),
                ("Back", () => _game.MoveForward(-0.18f)),
                ("Strafe right", () => _game.MoveSideways(0.18f)));
        }

        var layoutParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom
        };
        rootLayout.AddView(controls, layoutParams);
    }

    private void AddButtonRow(LinearLayout parent, params (string Text, Action Move)[] actions)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var (text, move) in actions)
        {
            var button = new global::Android.Widget.Button(this) { Text = text, TextSize = 12 };
            button.Click += (_, _) =>
            {
                move();
                UpdateObjective();
            };
            row.AddView(button, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        }
        parent.AddView(row);
    }

    private void UpdateObjective()
    {
        if (_objectiveLabel == null)
            return;

        if (_sceneMode == GameSceneMode.SpaceDemo)
        {
            _objectiveLabel.Text = "Enterprise in orbit · drag controls below to explore";
            return;
        }

        var objective = _game.ExitUnlocked ? "Exit unlocked" : "Collect diamonds";
        _objectiveLabel.Text = $"Level {_game.Level}  |  {_game.Collected}/{_game.DiamondGoal}  |  {objective}";
    }

    protected override void OnResume()
    {
        base.OnResume();
        _glSurfaceView?.OnResume();
    }

    protected override void OnPause()
    {
        base.OnPause();
        _glSurfaceView?.OnPause();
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
