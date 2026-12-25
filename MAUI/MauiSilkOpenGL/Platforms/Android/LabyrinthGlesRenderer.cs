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
    private readonly float[] _mvp = new float[16];
    private FloatBuffer? _vertices;
    private FloatBuffer? _diamondVertices;
    private int _diamondVertexCount;
    private readonly Dictionary<string, int> _textures = new(StringComparer.OrdinalIgnoreCase);
    private int _program;
    private int _positionLocation;
    private int _textureCoordinateLocation;
    private int _colorLocation;
    private int _viewProjectionLocation;
    private int _textureLocation;
    private int _useTextureLocation;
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
varying vec2 vTexCoord;
varying vec3 vColor;
void main() {
    vec4 color = vec4(vColor, 1.0);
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
        LoadTextures();
        var diamondMesh = LabyrinthMesh.BuildDiamondVertices();
        _diamondVertexCount = diamondMesh.Length / 8;
        var diamondBuffer = ByteBuffer.AllocateDirect(diamondMesh.Length * sizeof(float));
        diamondBuffer.Order(ByteOrder.NativeOrder());
        _diamondVertices = diamondBuffer.AsFloatBuffer();
        _diamondVertices.Put(diamondMesh);
        _diamondVertices.Position(0);
        _meshRevision = -1;
    }

    public void OnSurfaceChanged(KhronosGL10? gl, int width, int height)
    {
        GLES20.GlViewport(0, 0, width, height);
        var aspect = (float)width / Math.Max(height, 1);
        Matrix.FrustumM(_projection, 0, -aspect, aspect, -1, 1, 0.08f, 160f);
    }

    public void OnDrawFrame(KhronosGL10? gl)
    {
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
            _diamondVertices.Position(0);
            GLES20.GlVertexAttribPointer(_positionLocation, 3, GLES20.GlFloat, false, stride, _diamondVertices);
            _diamondVertices.Position(3);
            GLES20.GlVertexAttribPointer(_textureCoordinateLocation, 2, GLES20.GlFloat, false, stride, _diamondVertices);
            _diamondVertices.Position(5);
            GLES20.GlVertexAttribPointer(_colorLocation, 3, GLES20.GlFloat, false, stride, _diamondVertices);
            GLES20.GlUniform1i(_useTextureLocation, 1);
            GLES20.GlBindTexture(GLES20.GlTexture2d, _textures["blue0.jpg"]);

            var elapsed = (float)_clock.Elapsed.TotalSeconds;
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
        }

        GLES20.GlBindTexture(GLES20.GlTexture2d, 0);
        GLES20.GlDisableVertexAttribArray(_positionLocation);
        GLES20.GlDisableVertexAttribArray(_textureCoordinateLocation);
        GLES20.GlDisableVertexAttribArray(_colorLocation);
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
