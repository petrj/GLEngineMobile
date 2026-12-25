using System.Diagnostics;
using System.Numerics;
using Silk.NET.OpenGL;
using ISilkWindow = Silk.NET.Windowing.IWindow;

namespace MauiSilkOpenGL.OpenGL;

internal sealed unsafe class LabyrinthGlRenderer : IDisposable
{
    private const float TileSize = 2.2f;
    private const float DiamondSpinSpeed = 1.6f; // radians/sec
    private readonly GL _gl;
    private readonly LabyrinthGame _game;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _diamondVao;
    private readonly uint _diamondVbo;
    private readonly uint _diamondVertexCount;
    private readonly uint _program;
    private readonly int _modelLocation;
    private readonly int _viewLocation;
    private readonly int _projectionLocation;
    private readonly int _textureLocation;
    private readonly int _useTextureLocation;
    private readonly Dictionary<string, uint> _textures = new(StringComparer.OrdinalIgnoreCase);
    private int _meshRevision = -1;
    private LabyrinthMeshBatch[] _batches = [];

    public LabyrinthGlRenderer(GL gl, LabyrinthGame game)
    {
        _gl = gl;
        _game = game;
        _program = CreateProgram();
        _modelLocation = _gl.GetUniformLocation(_program, "uModel");
        _viewLocation = _gl.GetUniformLocation(_program, "uView");
        _projectionLocation = _gl.GetUniformLocation(_program, "uProjection");
        _textureLocation = _gl.GetUniformLocation(_program, "uTexture");
        _useTextureLocation = _gl.GetUniformLocation(_program, "uUseTexture");
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        ConfigureVertexLayout(_vao, _vbo);

        var diamondVertices = LabyrinthMesh.BuildDiamondVertices();
        _diamondVertexCount = (uint)(diamondVertices.Length / 8);
        _diamondVao = _gl.GenVertexArray();
        _diamondVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_diamondVao, _diamondVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _diamondVbo);
        fixed (float* data = diamondVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(diamondVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);

        LoadTextures();
    }

    private void ConfigureVertexLayout(uint vao, uint vbo)
    {
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        var stride = (uint)(8 * sizeof(float));
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, stride, (void*)(5 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.BindVertexArray(0);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
    }

    public unsafe void Render(ISilkWindow window)
    {
        var snapshot = _game.CreateSnapshot();
        UpdateMesh(snapshot);
        var position = snapshot.Position;
        var yaw = snapshot.Yaw * (MathF.PI / 180f);
        var eye = new Vector3(position.X, 1.15f, position.Y);
        var direction = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        var view = Matrix4x4.CreateLookAt(eye, eye + direction, Vector3.UnitY);
        var size = window.FramebufferSize;
        var aspect = size.X > 0 && size.Y > 0 ? (float)size.X / size.Y : 1f;
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3f, aspect, 0.08f, 160f);

        var identity = Matrix4x4.Identity;
        _gl.UseProgram(_program);
        _gl.BindVertexArray(_vao);
        _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&identity);
        _gl.UniformMatrix4(_viewLocation, 1, false, (float*)&view);
        _gl.UniformMatrix4(_projectionLocation, 1, false, (float*)&projection);
        _gl.Uniform1(_textureLocation, 0);
        _gl.ActiveTexture(TextureUnit.Texture0);
        foreach (var batch in _batches)
        {
            var useTexture = batch.Texture != null;
            _gl.Uniform1(_useTextureLocation, useTexture ? 1 : 0);
            if (batch.Texture != null)
                _gl.BindTexture(TextureTarget.Texture2D, _textures[batch.Texture]);
            _gl.DrawArrays(PrimitiveType.Triangles, batch.FirstVertex, (uint)batch.VertexCount);
        }

        if (snapshot.Diamonds.Length > 0)
        {
            var elapsed = (float)_clock.Elapsed.TotalSeconds;
            _gl.BindVertexArray(_diamondVao);
            _gl.Uniform1(_useTextureLocation, 1);
            _gl.BindTexture(TextureTarget.Texture2D, _textures["blue0.jpg"]);
            foreach (var cell in snapshot.Diamonds)
            {
                var phase = cell.X * 1.1f + cell.Z * 1.7f;
                var model = Matrix4x4.CreateRotationY(elapsed * DiamondSpinSpeed + phase)
                    * Matrix4x4.CreateTranslation(cell.X * TileSize, LabyrinthMesh.DiamondHeight, cell.Z * TileSize);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&model);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _diamondVertexCount);
            }
        }

        _gl.BindTexture(TextureTarget.Texture2D, 0);
        _gl.BindVertexArray(0);
    }

    private unsafe void UpdateMesh(LabyrinthSnapshot snapshot)
    {
        if (_meshRevision == snapshot.Revision)
            return;

        var mesh = LabyrinthMesh.Build(snapshot);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* data = mesh.Vertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Vertices.Length * sizeof(float)), data, BufferUsageARB.DynamicDraw);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
        _batches = mesh.Batches;
        _meshRevision = snapshot.Revision;
    }

    private unsafe void LoadTextures()
    {
        foreach (var fileName in LabyrinthTextureLoader.TextureFiles)
        {
            var image = LabyrinthTextureLoader.Load($"Textures/{fileName}");
            var texture = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.Texture2D, texture);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
            fixed (byte* pixels = image.Data)
                _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            _gl.GenerateMipmap(TextureTarget.Texture2D);
            _textures.Add(fileName, texture);
        }
        _gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    private uint CreateProgram()
    {
        var isMobile = DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.iOS;
        var version = isMobile ? "#version 300 es\nprecision mediump float;\n" : "#version 330 core\n";
        var vertexSource = version + @"
layout (location = 0) in vec3 aPosition;
layout (location = 1) in vec2 aTexCoord;
layout (location = 2) in vec3 aColor;
uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProjection;
out vec2 vTexCoord;
out vec3 vColor;
void main()
{
    gl_Position = uProjection * uView * uModel * vec4(aPosition, 1.0);
    vTexCoord = aTexCoord;
    vColor = aColor;
}";
        var fragmentSource = version + @"
uniform sampler2D uTexture;
uniform bool uUseTexture;
in vec2 vTexCoord;
in vec3 vColor;
out vec4 FragColor;
void main()
{
    vec4 color = vec4(vColor, 1.0);
    FragColor = uUseTexture ? color * texture(uTexture, vTexCoord) : color;
}";

        var vertexShader = CompileShader(ShaderType.VertexShader, vertexSource);
        var fragmentShader = CompileShader(ShaderType.FragmentShader, fragmentSource);
        var program = _gl.CreateProgram();
        _gl.AttachShader(program, vertexShader);
        _gl.AttachShader(program, fragmentShader);
        _gl.LinkProgram(program);
        _gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out var linkStatus);
        _gl.DetachShader(program, vertexShader);
        _gl.DetachShader(program, fragmentShader);
        _gl.DeleteShader(vertexShader);
        _gl.DeleteShader(fragmentShader);
        if (linkStatus == 0)
        {
            var log = _gl.GetProgramInfoLog(program);
            _gl.DeleteProgram(program);
            throw new InvalidOperationException($"Labyrinth shader linking failed: {log}");
        }

        return program;
    }

    private uint CompileShader(ShaderType type, string source)
    {
        var shader = _gl.CreateShader(type);
        _gl.ShaderSource(shader, source);
        _gl.CompileShader(shader);
        _gl.GetShader(shader, ShaderParameterName.CompileStatus, out var status);
        if (status != 0)
            return shader;

        var log = _gl.GetShaderInfoLog(shader);
        _gl.DeleteShader(shader);
        throw new InvalidOperationException($"Labyrinth {type} compilation failed: {log}");
    }

    public void Dispose()
    {
        foreach (var texture in _textures.Values)
            _gl.DeleteTexture(texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteBuffer(_diamondVbo);
        _gl.DeleteVertexArray(_diamondVao);
        _gl.DeleteProgram(_program);
    }
}
