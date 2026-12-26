#if ANDROID
using System.Diagnostics;
using Android.Opengl;
using Java.Nio;
using MauiSilkOpenGL.OpenGL;
using KhronosEglConfig = Javax.Microedition.Khronos.Egl.EGLConfig;
using KhronosGL10 = Javax.Microedition.Khronos.Opengles.IGL10;

namespace MauiSilkOpenGL.Platforms.Android;

internal sealed class LabyrinthGlesRenderer : Java.Lang.Object, GLSurfaceView.IRenderer
{
    private const float TileSize = 2.2f;
    private const float DiamondSpinSpeedDeg = 92f; // degrees/sec
    private readonly LabyrinthGame _game;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly float[] _projection = new float[16];
    private readonly float[] _view = new float[16];
    private readonly float[] _viewProjection = new float[16];
    private readonly float[] _model = new float[16];
    private readonly float[] _alienModel = new float[16];
    private readonly float[] _mvp = new float[16];
    private readonly float[] _identity = new float[16];
    private FloatBuffer? _vertices;
    private FloatBuffer? _arrivalFadeVertices;
    private FloatBuffer? _diamondVertices;
    private int _diamondVertexCount;
    private FloatBuffer? _alienVertices;
    private int _alienVertexCount;
    private FloatBuffer? _alienLeftArmVertices;
    private int _alienLeftArmVertexCount;
    private FloatBuffer? _alienRightArmVertices;
    private int _alienRightArmVertexCount;
    private FloatBuffer? _mechanicSpiderVertices;
    private int _mechanicSpiderVertexCount;
    private FloatBuffer? _mechanicSpiderCableVertices;
    private int _mechanicSpiderCableVertexCount;
    private FloatBuffer? _beamVertices;
    private int _beamVertexCount;
    private FloatBuffer? _ringVertices;
    private int _ringVertexCount;
    private double _lastElapsedSeconds;
    private readonly Dictionary<string, int> _textures = new(StringComparer.OrdinalIgnoreCase);
    private int _program;
    private int _positionLocation;
    private int _textureCoordinateLocation;
    private int _colorLocation;
    private int _viewProjectionLocation;
    private int _textureLocation;
    private int _useTextureLocation;
    private int _alphaLocation;
    private int _tintLocation;
    private LabyrinthMeshBatch[] _batches = [];
    private int _meshRevision = -1;

    public LabyrinthGlesRenderer(LabyrinthGame game)
    {
        _game = game;
    }

    public void OnSurfaceCreated(KhronosGL10? gl, KhronosEglConfig? config)
    {
        GLES20.GlEnable(GLES20.GlDepthTest);
        GLES20.GlClearColor(0.055f, 0.075f, 0.11f, 1f);
        _textures.Clear();
        var vertexShader = LoadShader(GLES20.GlVertexShader, @"
attribute vec3 aPosition;
attribute vec2 aTexCoord;
attribute vec3 aColor;
uniform mat4 uViewProjection;
varying vec2 vTexCoord;
varying vec3 vColor;
void main() {
    gl_Position = uViewProjection * vec4(aPosition, 1.0);
    vTexCoord = aTexCoord;
    vColor = aColor;
}");
        var fragmentShader = LoadShader(GLES20.GlFragmentShader, @"
precision mediump float;
uniform sampler2D uTexture;
uniform bool uUseTexture;
uniform float uAlpha;
uniform vec3 uTint;
varying vec2 vTexCoord;
varying vec3 vColor;
void main() {
    vec4 color = vec4(vColor * uTint, uAlpha);
    gl_FragColor = uUseTexture ? color * texture2D(uTexture, vTexCoord) : color;
}");

        _program = GLES20.GlCreateProgram();
        GLES20.GlAttachShader(_program, vertexShader);
        GLES20.GlAttachShader(_program, fragmentShader);
        GLES20.GlLinkProgram(_program);
        GLES20.GlDeleteShader(vertexShader);
        GLES20.GlDeleteShader(fragmentShader);
        var linkStatus = new int[1];
        GLES20.GlGetProgramiv(_program, GLES20.GlLinkStatus, linkStatus, 0);
        if (linkStatus[0] == 0)
        {
            var log = GLES20.GlGetProgramInfoLog(_program);
            GLES20.GlDeleteProgram(_program);
            throw new InvalidOperationException($"Labyrinth OpenGL ES shader linking failed: {log}");
        }

        _positionLocation = GLES20.GlGetAttribLocation(_program, "aPosition");
        _textureCoordinateLocation = GLES20.GlGetAttribLocation(_program, "aTexCoord");
        _colorLocation = GLES20.GlGetAttribLocation(_program, "aColor");
        _viewProjectionLocation = GLES20.GlGetUniformLocation(_program, "uViewProjection");
        _textureLocation = GLES20.GlGetUniformLocation(_program, "uTexture");
        _useTextureLocation = GLES20.GlGetUniformLocation(_program, "uUseTexture");
        _alphaLocation = GLES20.GlGetUniformLocation(_program, "uAlpha");
        _tintLocation = GLES20.GlGetUniformLocation(_program, "uTint");
        LoadTextures();
        var diamondMesh = LabyrinthMesh.BuildDiamondVertices();
        _diamondVertexCount = diamondMesh.Length / 8;
        var diamondBuffer = ByteBuffer.AllocateDirect(diamondMesh.Length * sizeof(float));
        diamondBuffer.Order(ByteOrder.NativeOrder());
        _diamondVertices = diamondBuffer.AsFloatBuffer();
        _diamondVertices.Put(diamondMesh);
        _diamondVertices.Position(0);

        var alienMesh = LabyrinthMesh.BuildAlienBodyVertices();
        _alienVertexCount = alienMesh.Length / 8;
        var alienBuffer = ByteBuffer.AllocateDirect(alienMesh.Length * sizeof(float));
        alienBuffer.Order(ByteOrder.NativeOrder());
        _alienVertices = alienBuffer.AsFloatBuffer();
        _alienVertices.Put(alienMesh);
        _alienVertices.Position(0);

        var alienLeftArmMesh = LabyrinthMesh.BuildAlienArmVertices(-1f);
        _alienLeftArmVertexCount = alienLeftArmMesh.Length / 8;
        var alienLeftArmBuffer = ByteBuffer.AllocateDirect(alienLeftArmMesh.Length * sizeof(float));
        alienLeftArmBuffer.Order(ByteOrder.NativeOrder());
        _alienLeftArmVertices = alienLeftArmBuffer.AsFloatBuffer();
        _alienLeftArmVertices.Put(alienLeftArmMesh);
        _alienLeftArmVertices.Position(0);

        var alienRightArmMesh = LabyrinthMesh.BuildAlienArmVertices(1f);
        _alienRightArmVertexCount = alienRightArmMesh.Length / 8;
        var alienRightArmBuffer = ByteBuffer.AllocateDirect(alienRightArmMesh.Length * sizeof(float));
        alienRightArmBuffer.Order(ByteOrder.NativeOrder());
        _alienRightArmVertices = alienRightArmBuffer.AsFloatBuffer();
        _alienRightArmVertices.Put(alienRightArmMesh);
        _alienRightArmVertices.Position(0);

        var mechanicSpiderMesh = LabyrinthMesh.BuildMechanicSpiderVertices();
        _mechanicSpiderVertexCount = mechanicSpiderMesh.Length / 8;
        var mechanicSpiderBuffer = ByteBuffer.AllocateDirect(mechanicSpiderMesh.Length * sizeof(float));
        mechanicSpiderBuffer.Order(ByteOrder.NativeOrder());
        _mechanicSpiderVertices = mechanicSpiderBuffer.AsFloatBuffer();
        _mechanicSpiderVertices.Put(mechanicSpiderMesh);
        _mechanicSpiderVertices.Position(0);

        var mechanicSpiderCableMesh = LabyrinthMesh.BuildMechanicSpiderCableVertices();
        _mechanicSpiderCableVertexCount = mechanicSpiderCableMesh.Length / 8;
        var mechanicSpiderCableBuffer = ByteBuffer.AllocateDirect(mechanicSpiderCableMesh.Length * sizeof(float));
        mechanicSpiderCableBuffer.Order(ByteOrder.NativeOrder());
        _mechanicSpiderCableVertices = mechanicSpiderCableBuffer.AsFloatBuffer();
        _mechanicSpiderCableVertices.Put(mechanicSpiderCableMesh);
        _mechanicSpiderCableVertices.Position(0);

        var beamMesh = LabyrinthMesh.BuildTeleportBeamVertices();
        _beamVertexCount = beamMesh.Length / 8;
        var beamBuffer = ByteBuffer.AllocateDirect(beamMesh.Length * sizeof(float));
        beamBuffer.Order(ByteOrder.NativeOrder());
        _beamVertices = beamBuffer.AsFloatBuffer();
        _beamVertices.Put(beamMesh);
        _beamVertices.Position(0);

        var ringMesh = LabyrinthMesh.BuildTeleportRingVertices();
        _ringVertexCount = ringMesh.Length / 8;
        var ringBuffer = ByteBuffer.AllocateDirect(ringMesh.Length * sizeof(float));
        ringBuffer.Order(ByteOrder.NativeOrder());
        _ringVertices = ringBuffer.AsFloatBuffer();
        _ringVertices.Put(ringMesh);
        _ringVertices.Position(0);

        var arrivalFadeMesh = new float[]
        {
            -1f, -1f, 0f, 0f, 0f, 1f, 1f, 1f,
             1f, -1f, 0f, 1f, 0f, 1f, 1f, 1f,
             1f,  1f, 0f, 1f, 1f, 1f, 1f, 1f,
            -1f, -1f, 0f, 0f, 0f, 1f, 1f, 1f,
             1f,  1f, 0f, 1f, 1f, 1f, 1f, 1f,
            -1f,  1f, 0f, 0f, 1f, 1f, 1f, 1f
        };
        var arrivalFadeBuffer = ByteBuffer.AllocateDirect(arrivalFadeMesh.Length * sizeof(float));
        arrivalFadeBuffer.Order(ByteOrder.NativeOrder());
        _arrivalFadeVertices = arrivalFadeBuffer.AsFloatBuffer();
        _arrivalFadeVertices.Put(arrivalFadeMesh);
        _arrivalFadeVertices.Position(0);
        Matrix.SetIdentityM(_identity, 0);

        _lastElapsedSeconds = _clock.Elapsed.TotalSeconds;
        _meshRevision = -1;
    }

    public void OnSurfaceChanged(KhronosGL10? gl, int width, int height)
    {
        GLES20.GlViewport(0, 0, width, height);
        var aspect = (float)width / Math.Max(height, 1);
        Matrix.PerspectiveM(_projection, 0, 60f, aspect, 0.08f, 160f);
    }

    public void OnDrawFrame(KhronosGL10? gl)
    {
        var elapsedSeconds = _clock.Elapsed.TotalSeconds;
        var dt = (float)(elapsedSeconds - _lastElapsedSeconds);
        _lastElapsedSeconds = elapsedSeconds;
        _game.Update(dt);

        GLES20.GlClear(GLES20.GlColorBufferBit | GLES20.GlDepthBufferBit);
        var snapshot = _game.CreateSnapshot();
        UpdateMesh(snapshot);

        var position = snapshot.Position;
        var yaw = snapshot.Yaw * (MathF.PI / 180f);
        var eyeX = position.X;
        var eyeZ = position.Y;
        Matrix.SetLookAtM(_view, 0,
            eyeX, 1.15f, eyeZ,
            eyeX + MathF.Sin(yaw), 1.15f, eyeZ + MathF.Cos(yaw),
            0, 1, 0);
        Matrix.MultiplyMM(_viewProjection, 0, _projection, 0, _view, 0);

        GLES20.GlUseProgram(_program);
        GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _viewProjection, 0);
        GLES20.GlUniform1i(_textureLocation, 0);
        GLES20.GlUniform1f(_alphaLocation, 1f);
        GLES20.GlUniform3f(_tintLocation, 1f, 1f, 1f);
        if (_vertices == null)
            return;

        const int stride = 8 * sizeof(float);
        _vertices.Position(0);
        GLES20.GlEnableVertexAttribArray(_positionLocation);
        GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _vertices);
        _vertices.Position(3);
        GLES20.GlEnableVertexAttribArray(_textureCoordinateLocation);
        GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _vertices);
        _vertices.Position(5);
        GLES20.GlEnableVertexAttribArray(_colorLocation);
        GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _vertices);
        GLES20.GlActiveTexture(GLES20.GlTexture0);
        foreach (var batch in _batches)
        {
            var useTexture = batch.Texture != null;
            GLES20.GlUniform1i(_useTextureLocation, useTexture ? 1 : 0);
            if (batch.Texture != null)
                GLES20.GlBindTexture(GLES20.GlTexture2d, _textures[batch.Texture]);
            GLES20.GlDrawArrays(GLES20.GlTriangles, batch.FirstVertex, batch.VertexCount);
        }

        if (_diamondVertices != null && snapshot.Diamonds.Length > 0)
        {
            var diamondTexture = snapshot.DiamondColor == DiamondColor.Blue ? "blue0.jpg" : "diamond_gray";
            var diamondTint = LabyrinthMesh.GetDiamondTint(snapshot.DiamondColor);
            _diamondVertices.Position(0);
            GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _diamondVertices);
            _diamondVertices.Position(3);
            GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _diamondVertices);
            _diamondVertices.Position(5);
            GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _diamondVertices);
            GLES20.GlUniform1i(_useTextureLocation, 1);
            GLES20.GlUniform3f(_tintLocation, diamondTint.X, diamondTint.Y, diamondTint.Z);
            GLES20.GlBindTexture(GLES20.GlTexture2d, _textures[diamondTexture]);

            var elapsed = (float)elapsedSeconds;
            foreach (var cell in snapshot.Diamonds)
            {
                var angleDeg = elapsed * DiamondSpinSpeedDeg + (cell.X * 63f + cell.Z * 97f);
                Matrix.SetIdentityM(_model, 0);
                Matrix.TranslateM(_model, 0, cell.X * TileSize, LabyrinthMesh.DiamondHeight, cell.Z * TileSize);
                Matrix.RotateM(_model, 0, angleDeg, 0f, 1f, 0f);
                Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _diamondVertexCount);
            }
            GLES20.GlUniform3f(_tintLocation, 1f, 1f, 1f);
        }

        if (_alienVertices != null &&
            (snapshot.Aliens.Length > 0 || snapshot.MechanicSpiders.Length > 0 || snapshot.IsLevelTransferActive ||
             snapshot.IsAlienHitPending || snapshot.IsLevelArrivalActive))
        {
            var elapsed = (float)elapsedSeconds;
            var hasBeam = snapshot.IsLevelTransferActive || snapshot.IsAlienHitPending || snapshot.IsLevelArrivalActive;
            const float radToDeg = 180f / MathF.PI;

            GLES20.GlUniform1i(_useTextureLocation, 0);
            GLES20.GlEnable(GLES20.GlBlend);
            GLES20.GlBlendFunc(GLES20.GlSrcAlpha, GLES20.GlOneMinusSrcAlpha);

            foreach (var alien in snapshot.Aliens)
            {
                var phase = alien.Position.X * 1.7f + alien.Position.Y * 2.3f;
                var bob = MathF.Sin(elapsed * 2.6f + phase) * 0.03f * Math.Min(alien.ScaleXZ, 1f);
                var yawDeg = alien.Yaw * radToDeg;
                var isTransitioning = alien.BeamIntensity > 0.01f;
                if (isTransitioning)
                    hasBeam = true;

                var flicker = isTransitioning
                    ? Math.Clamp(0.62f + 0.38f * MathF.Sin(elapsed * 46f + phase) * MathF.Cos(elapsed * 29f + phase), 0.22f, 1f)
                    : 1f;
                var alienAlpha = Math.Clamp(alien.Alpha * flicker, 0f, 1f);
                var tint = LabyrinthMesh.GetAlienTint(alien.Color);

                GLES20.GlUniform1f(_alphaLocation, alienAlpha);
                GLES20.GlUniform3f(_tintLocation, tint.X, tint.Y, tint.Z);
                Matrix.SetIdentityM(_alienModel, 0);
                Matrix.TranslateM(_alienModel, 0, alien.Position.X, alien.HeightOffset + bob, alien.Position.Y);
                Matrix.RotateM(_alienModel, 0, yawDeg, 0f, 1f, 0f);
                Matrix.ScaleM(_alienModel, 0, alien.ScaleXZ, alien.ScaleY, alien.ScaleXZ);

                _alienVertices.Position(0);
                GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _alienVertices);
                _alienVertices.Position(3);
                GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _alienVertices);
                _alienVertices.Position(5);
                GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _alienVertices);
                Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _alienModel, 0);
                GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _alienVertexCount);

                // Each arm independently reaches randomly toward the player with a subtle organic sway
                if (_alienRightArmVertices != null)
                {
                    var rightReachDeg = alien.RightArmAngle * radToDeg;
                    var rightSwayDeg = (0.06f * MathF.Sin(elapsed * 2.1f + phase)) * radToDeg;
                    Array.Copy(_alienModel, _model, 16);
                    Matrix.TranslateM(_model, 0, LabyrinthMesh.AlienRightShoulder.X, LabyrinthMesh.AlienRightShoulder.Y, LabyrinthMesh.AlienRightShoulder.Z);
                    Matrix.RotateM(_model, 0, -rightReachDeg, 1f, 0f, 0f);
                    Matrix.RotateM(_model, 0, rightSwayDeg, 0f, 0f, 1f);
                    _alienRightArmVertices.Position(0);
                    GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _alienRightArmVertices);
                    _alienRightArmVertices.Position(3);
                    GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _alienRightArmVertices);
                    _alienRightArmVertices.Position(5);
                    GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _alienRightArmVertices);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _alienRightArmVertexCount);
                }

                if (_alienLeftArmVertices != null)
                {
                    var leftReachDeg = alien.LeftArmAngle * radToDeg;
                    var leftSwayDeg = (-0.05f * MathF.Sin(elapsed * 1.8f + phase + 0.8f)) * radToDeg;
                    Array.Copy(_alienModel, _model, 16);
                    Matrix.TranslateM(_model, 0, LabyrinthMesh.AlienLeftShoulder.X, LabyrinthMesh.AlienLeftShoulder.Y, LabyrinthMesh.AlienLeftShoulder.Z);
                    Matrix.RotateM(_model, 0, -leftReachDeg, 1f, 0f, 0f);
                    Matrix.RotateM(_model, 0, leftSwayDeg, 0f, 0f, 1f);
                    _alienLeftArmVertices.Position(0);
                    GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _alienLeftArmVertices);
                    _alienLeftArmVertices.Position(3);
                    GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _alienLeftArmVertices);
                    _alienLeftArmVertices.Position(5);
                    GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _alienLeftArmVertices);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _alienLeftArmVertexCount);
                }
            }

            if (_mechanicSpiderVertices != null && _mechanicSpiderCableVertices != null)
            {
                GLES20.GlUniform1f(_alphaLocation, 1f);
                GLES20.GlUniform3f(_tintLocation, 1f, 1f, 1f);

                foreach (var spider in snapshot.MechanicSpiders)
                {
                    var cableStartY = spider.Height + LabyrinthMesh.MechanicSpiderCableAnchorHeight;
                    var cableLength = MathF.Max(0f, LabyrinthMesh.CeilingHeight - cableStartY);
                    if (cableLength > 0f)
                    {
                        _mechanicSpiderCableVertices.Position(0);
                        GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _mechanicSpiderCableVertices);
                        _mechanicSpiderCableVertices.Position(3);
                        GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _mechanicSpiderCableVertices);
                        _mechanicSpiderCableVertices.Position(5);
                        GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _mechanicSpiderCableVertices);

                        Matrix.SetIdentityM(_model, 0);
                        Matrix.TranslateM(_model, 0, spider.Position.X, cableStartY, spider.Position.Y);
                        Matrix.ScaleM(_model, 0, 1f, cableLength, 1f);
                        Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                        GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                        GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _mechanicSpiderCableVertexCount);
                    }

                    _mechanicSpiderVertices.Position(0);
                    GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _mechanicSpiderVertices);
                    _mechanicSpiderVertices.Position(3);
                    GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _mechanicSpiderVertices);
                    _mechanicSpiderVertices.Position(5);
                    GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _mechanicSpiderVertices);

                    Matrix.SetIdentityM(_alienModel, 0);
                    Matrix.TranslateM(_alienModel, 0, spider.Position.X, spider.Height, spider.Position.Y);
                    Matrix.RotateM(_alienModel, 0, spider.Yaw * radToDeg, 0f, 1f, 0f);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _alienModel, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _mechanicSpiderVertexCount);
                }
            }

            GLES20.GlUniform3f(_tintLocation, 1f, 1f, 1f);

            if (hasBeam && _beamVertices != null && _ringVertices != null)
            {
                GLES20.GlDepthMask(false);
                GLES20.GlBlendFunc(GLES20.GlSrcAlpha, GLES20.GlOne);

                _beamVertices.Position(0);
                GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _beamVertices);
                _beamVertices.Position(3);
                GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _beamVertices);
                _beamVertices.Position(5);
                GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _beamVertices);
                foreach (var alien in snapshot.Aliens)
                {
                    if (alien.BeamIntensity <= 0.01f)
                        continue;

                    var beamScaleXZ = 0.72f + 0.45f * alien.BeamIntensity;
                    GLES20.GlUniform1f(_alphaLocation, alien.BeamIntensity * 0.34f);
                    Matrix.SetIdentityM(_model, 0);
                    Matrix.TranslateM(_model, 0, alien.Position.X, 0f, alien.Position.Y);
                    Matrix.RotateM(_model, 0, elapsed * 126f + alien.Position.X * 57f, 0f, 1f, 0f);
                    Matrix.ScaleM(_model, 0, beamScaleXZ, 1f, beamScaleXZ);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _beamVertexCount);
                }

                _ringVertices.Position(0);
                GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _ringVertices);
                _ringVertices.Position(3);
                GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _ringVertices);
                _ringVertices.Position(5);
                GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _ringVertices);
                foreach (var alien in snapshot.Aliens)
                {
                    if (alien.BeamIntensity <= 0.01f)
                        continue;

                    GLES20.GlUniform1f(_alphaLocation, alien.BeamIntensity * 0.85f);
                    var sweep = alien.IsAppearing ? alien.EffectProgress : 1f - alien.EffectProgress;
                    var y1 = 0.08f + sweep * 1.92f;
                    var y2 = 2.00f - sweep * 1.92f;
                    var rScale1 = 0.80f + 0.40f * alien.BeamIntensity;
                    var rScale2 = 1.05f + 0.28f * alien.BeamIntensity;

                    Matrix.SetIdentityM(_model, 0);
                    Matrix.TranslateM(_model, 0, alien.Position.X, y1, alien.Position.Y);
                    Matrix.ScaleM(_model, 0, rScale1, 1f, rScale1);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _ringVertexCount);

                    Matrix.SetIdentityM(_model, 0);
                    Matrix.TranslateM(_model, 0, alien.Position.X, y2, alien.Position.Y);
                    Matrix.ScaleM(_model, 0, rScale2, 1f, rScale2);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _ringVertexCount);
                }

                if (snapshot.IsLevelTransferActive || snapshot.IsAlienHitPending || snapshot.IsLevelArrivalActive)
                {
                    var effectCell = snapshot.IsLevelArrivalActive ? snapshot.StartCell : snapshot.ExitCell;
                    var effectX = snapshot.IsAlienHitPending ? snapshot.Position.X : effectCell.X * TileSize;
                    var effectZ = snapshot.IsAlienHitPending ? snapshot.Position.Y : effectCell.Z * TileSize;
                    var effectProgress = snapshot.IsLevelArrivalActive
                        ? snapshot.LevelArrivalProgress
                        : snapshot.IsAlienHitPending
                            ? snapshot.AlienHitProgress
                            : snapshot.LevelTransferProgress;
                    var progress = Math.Clamp(effectProgress, 0f, 1f);
                    GLES20.GlUniform1f(_alphaLocation, 0.34f + progress * 0.28f);

                    _beamVertices!.Position(0);
                    GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _beamVertices);
                    _beamVertices.Position(3);
                    GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _beamVertices);
                    _beamVertices.Position(5);
                    GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _beamVertices);

                    Matrix.SetIdentityM(_model, 0);
                    Matrix.TranslateM(_model, 0, effectX, 0f, effectZ);
                    Matrix.RotateM(_model, 0, elapsed * 126f + effectX * 57f, 0f, 1f, 0f);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _beamVertexCount);

                    _ringVertices!.Position(0);
                    GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _ringVertices);
                    _ringVertices.Position(3);
                    GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _ringVertices);
                    _ringVertices.Position(5);
                    GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _ringVertices);

                    var y1 = 0.08f + progress * 1.92f;
                    var y2 = 2.00f - progress * 1.92f;
                    GLES20.GlUniform1f(_alphaLocation, 0.85f);
                    Matrix.SetIdentityM(_model, 0);
                    Matrix.TranslateM(_model, 0, effectX, y1, effectZ);
                    Matrix.ScaleM(_model, 0, 1.20f, 1f, 1.20f);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _ringVertexCount);

                    Matrix.SetIdentityM(_model, 0);
                    Matrix.TranslateM(_model, 0, effectX, y2, effectZ);
                    Matrix.ScaleM(_model, 0, 1.42f, 1f, 1.42f);
                    Matrix.MultiplyMM(_mvp, 0, _viewProjection, 0, _model, 0);
                    GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _mvp, 0);
                    GLES20.GlDrawArrays(GLES20.GlTriangles, 0, _ringVertexCount);
                }

                GLES20.GlDepthMask(true);
                GLES20.GlBlendFunc(GLES20.GlSrcAlpha, GLES20.GlOneMinusSrcAlpha);
            }

            GLES20.GlDisable(GLES20.GlBlend);
            GLES20.GlUniform1f(_alphaLocation, 1f);
        }

        var sceneVisibility = snapshot.IsLevelArrivalActive
            ? snapshot.LevelArrivalProgress
            : snapshot.IsAlienHitPending
                ? 1f - snapshot.AlienHitProgress
                : snapshot.IsLevelTransferActive
                    ? 1f - snapshot.LevelTransferProgress
                    : 1f;
        if (sceneVisibility < 1f && _arrivalFadeVertices != null)
            DrawSceneFade(sceneVisibility);

        GLES20.GlBindTexture(GLES20.GlTexture2d, 0);
        GLES20.GlDisableVertexAttribArray(_positionLocation);
        GLES20.GlDisableVertexAttribArray(_textureCoordinateLocation);
        GLES20.GlDisableVertexAttribArray(_colorLocation);
    }

    private void DrawSceneFade(float visibility)
    {
        const int stride = 8 * sizeof(float);
        var fadeVertices = _arrivalFadeVertices!;
        fadeVertices.Position(0);
        GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, fadeVertices);
        fadeVertices.Position(3);
        GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, fadeVertices);
        fadeVertices.Position(5);
        GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, fadeVertices);

        GLES20.GlUniformMatrix4fv(_viewProjectionLocation, 1, false, _identity, 0);
        GLES20.GlUniform1i(_useTextureLocation, 0);
        GLES20.GlUniform1f(_alphaLocation, 1f - Math.Clamp(visibility, 0f, 1f));
        GLES20.GlUniform3f(_tintLocation, 0f, 0f, 0f);
        GLES20.GlEnable(GLES20.GlBlend);
        GLES20.GlBlendFunc(GLES20.GlSrcAlpha, GLES20.GlOneMinusSrcAlpha);
        GLES20.GlDisable(GLES20.GlDepthTest);
        GLES20.GlDepthMask(false);
        GLES20.GlDrawArrays(GLES20.GlTriangles, 0, 6);
        GLES20.GlDepthMask(true);
        GLES20.GlEnable(GLES20.GlDepthTest);
        GLES20.GlDisable(GLES20.GlBlend);
        GLES20.GlUniform1f(_alphaLocation, 1f);
        GLES20.GlUniform3f(_tintLocation, 1f, 1f, 1f);
    }

    private void UpdateMesh(LabyrinthSnapshot snapshot)
    {
        if (_meshRevision == snapshot.Revision)
            return;

        var mesh = LabyrinthMesh.Build(snapshot);
        var byteBuffer = ByteBuffer.AllocateDirect(mesh.Vertices.Length * sizeof(float));
        byteBuffer.Order(ByteOrder.NativeOrder());
        _vertices = byteBuffer.AsFloatBuffer();
        _vertices.Put(mesh.Vertices);
        _vertices.Position(0);
        _batches = mesh.Batches;
        _meshRevision = snapshot.Revision;
    }

    private void LoadTextures()
    {
        foreach (var fileName in LabyrinthTextureLoader.TextureFiles)
        {
            var image = LabyrinthTextureLoader.Load($"Textures/{fileName}");
            var textureIds = new int[1];
            GLES20.GlGenTextures(1, textureIds, 0);
            var texture = textureIds[0];
            GLES20.GlBindTexture(GLES20.GlTexture2d, texture);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMinFilter, GLES20.GlLinearMipmapLinear);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMagFilter, GLES20.GlLinear);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapS, GLES20.GlClampToEdge);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapT, GLES20.GlClampToEdge);

            var pixels = ByteBuffer.AllocateDirect(image.Data.Length);
            pixels.Put(image.Data);
            pixels.Position(0);
            GLES20.GlTexImage2D(
                GLES20.GlTexture2d, 0, GLES20.GlRgba, image.Width, image.Height, 0,
                GLES20.GlRgba, GLES20.GlUnsignedByte, pixels);
            GLES20.GlGenerateMipmap(GLES20.GlTexture2d);
            _textures.Add(fileName, texture);

            if (string.Equals(fileName, "blue0.jpg", StringComparison.OrdinalIgnoreCase))
            {
                var grayData = LabyrinthTextureLoader.CreateGrayscaleHighlightCopy(image.Data);
                var grayIds = new int[1];
                GLES20.GlGenTextures(1, grayIds, 0);
                var grayTexture = grayIds[0];
                GLES20.GlBindTexture(GLES20.GlTexture2d, grayTexture);
                GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMinFilter, GLES20.GlLinearMipmapLinear);
                GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMagFilter, GLES20.GlLinear);
                GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapS, GLES20.GlClampToEdge);
                GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapT, GLES20.GlClampToEdge);
                var grayPixels = ByteBuffer.AllocateDirect(grayData.Length);
                grayPixels.Put(grayData);
                grayPixels.Position(0);
                GLES20.GlTexImage2D(
                    GLES20.GlTexture2d, 0, GLES20.GlRgba, image.Width, image.Height, 0,
                    GLES20.GlRgba, GLES20.GlUnsignedByte, grayPixels);
                GLES20.GlGenerateMipmap(GLES20.GlTexture2d);
                _textures.Add("diamond_gray", grayTexture);
            }
        }
        GLES20.GlBindTexture(GLES20.GlTexture2d, 0);
    }

    private static int LoadShader(int type, string source)
    {
        var shader = GLES20.GlCreateShader(type);
        GLES20.GlShaderSource(shader, source);
        GLES20.GlCompileShader(shader);
        var status = new int[1];
        GLES20.GlGetShaderiv(shader, GLES20.GlCompileStatus, status, 0);
        if (status[0] != 0)
            return shader;

        var log = GLES20.GlGetShaderInfoLog(shader);
        GLES20.GlDeleteShader(shader);
        throw new InvalidOperationException($"Labyrinth OpenGL ES shader compilation failed: {log}");
    }
}
#endif
