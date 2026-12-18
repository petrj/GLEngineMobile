using System.Numerics;
using Silk.NET.OpenGL;
using ISilkWindow = Silk.NET.Windowing.IWindow;

namespace MauiSilkOpenGL.OpenGL;

internal sealed record SpaceDemoMeshBatch(string? Texture, int FirstVertex, int VertexCount);

internal sealed unsafe class SpaceDemoGlRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly SpaceDemoModel _space;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _program;
    private readonly int _viewLocation;
    private readonly int _projectionLocation;
    private readonly int _textureLocation;
    private readonly int _useTextureLocation;
    private readonly Dictionary<string, uint> _textures = new(StringComparer.OrdinalIgnoreCase);
    private SpaceDemoMeshBatch[] _batches = [];
    private int _triangleVertexCount;
    private int _starVertexCount;
    private float _lastMeshTime = -1f;
    private readonly float[] _stars = CreateStars();

    public SpaceDemoGlRenderer(GL gl, SpaceDemoModel space)
    {
        _gl = gl;
        _space = space;
        _program = CreateProgram();
        _viewLocation = _gl.GetUniformLocation(_program, "uView");
        _projectionLocation = _gl.GetUniformLocation(_program, "uProjection");
        _textureLocation = _gl.GetUniformLocation(_program, "uTexture");
        _useTextureLocation = _gl.GetUniformLocation(_program, "uUseTexture");
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        var stride = (uint)(8 * sizeof(float));
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, stride, (void*)(5 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.BindVertexArray(0);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
        LoadTextures();
    }

    public void Render(ISilkWindow window)
    {
        var snapshot = _space.CreateSnapshot();
        UpdateMesh(snapshot);
        var yaw = snapshot.Yaw * (MathF.PI / 180f);
        var pitch = snapshot.Pitch * (MathF.PI / 180f);
        var camera = new Vector3(
            snapshot.Distance * MathF.Cos(pitch) * MathF.Sin(yaw),
            snapshot.Distance * MathF.Sin(pitch),
            snapshot.Distance * MathF.Cos(pitch) * MathF.Cos(yaw));
        var view = Matrix4x4.CreateLookAt(camera, Vector3.Zero, Vector3.UnitY);
        var size = window.FramebufferSize;
        var aspect = size.X > 0 && size.Y > 0 ? (float)size.X / size.Y : 1f;
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.1f, 140f);

        _gl.UseProgram(_program);
        _gl.BindVertexArray(_vao);
        _gl.UniformMatrix4(_viewLocation, 1, false, (float*)&view);
        _gl.UniformMatrix4(_projectionLocation, 1, false, (float*)&projection);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.Uniform1(_textureLocation, 0);
        foreach (var batch in _batches)
        {
            var useTexture = batch.Texture != null;
            _gl.Uniform1(_useTextureLocation, useTexture ? 1 : 0);
            if (batch.Texture != null)
                _gl.BindTexture(TextureTarget.Texture2D, _textures[batch.Texture]);
            _gl.DrawArrays(PrimitiveType.Triangles, batch.FirstVertex, (uint)batch.VertexCount);
        }
        _gl.BindTexture(TextureTarget.Texture2D, 0);
        _gl.Uniform1(_useTextureLocation, 0);
        _gl.DrawArrays(PrimitiveType.Points, _triangleVertexCount, (uint)_starVertexCount);
        _gl.BindVertexArray(0);
    }

    private void UpdateMesh(SpaceDemoSnapshot snapshot)
    {
        if (_lastMeshTime >= 0 && snapshot.Time - _lastMeshTime < 1f / 30f)
            return;

        var vertices = new List<float>(100_000);
        var batches = new List<SpaceDemoMeshBatch>();
        var earthRotation = snapshot.Time * 1.74533f;
        var firstVertex = vertices.Count / 8;
        AddSphere(vertices, Vector3.Zero, 2f, 32, 20, earthRotation, (_, _) => Vector3.One, "earth.jpg");
        AddBatch(batches, "earth.jpg", firstVertex, vertices.Count / 8);

        const float orbitRate = 0.69813f;
        var moonAngle = MathF.PI * 1.5f + snapshot.Time * orbitRate;
        var moonOrbitU = new Vector3(1f, 0.2f, 0f);
        var moonOrbitV = new Vector3(0f, 1f, -1f);
        var moonPosition = 3f * (MathF.Cos(moonAngle) * moonOrbitU + MathF.Sin(moonAngle) * moonOrbitV);
        firstVertex = vertices.Count / 8;
        AddOrbit(vertices, Vector3.Zero, 3f, moonOrbitU, moonOrbitV, new Vector3(0.28f, 0.38f, 0.55f));
        AddBatch(batches, null, firstVertex, vertices.Count / 8);
        firstVertex = vertices.Count / 8;
        AddSphere(vertices, moonPosition, 0.52f, 16, 10, 0, (_, _) => Vector3.One, "moon.jpg",
            new Vector3(95f, 30f, 90f - snapshot.Time * 5f));
        AddBatch(batches, "moon.jpg", firstVertex, vertices.Count / 8);

        var shipAngle = -snapshot.Time * 1.0472f + MathF.PI / 2f;
        var shipPosition = new Vector3(MathF.Cos(shipAngle) * 6f, MathF.Sin(shipAngle) * 0.8f, MathF.Sin(shipAngle) * 5f);
        firstVertex = vertices.Count / 8;
        AddOrbit(vertices, Vector3.Zero, 6f, 5f, new Vector3(0.32f, 0.4f, 0.56f));
        AddBatch(batches, null, firstVertex, vertices.Count / 8);
        firstVertex = vertices.Count / 8;
        AddEnterprise(vertices, shipPosition, MathF.PI - shipAngle);
        AddBatch(batches, "tex.jpg", firstVertex, vertices.Count / 8);
        firstVertex = vertices.Count / 8;
        AddCube(vertices, new Vector3(10, 0, 4), 2f);
        AddBatch(batches, "borg.png", firstVertex, vertices.Count / 8);

        _triangleVertexCount = vertices.Count / 8;
        vertices.AddRange(_stars);
        _starVertexCount = _stars.Length / 8;
        _batches = batches.ToArray();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        var mesh = vertices.ToArray();
        fixed (float* data = mesh)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Length * sizeof(float)), data, BufferUsageARB.DynamicDraw);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
        _lastMeshTime = snapshot.Time;
    }

    private static void AddBatch(List<SpaceDemoMeshBatch> batches, string? texture, int firstVertex, int endVertex) =>
        batches.Add(new SpaceDemoMeshBatch(texture, firstVertex, endVertex - firstVertex));

    private static Vector3 EarthColor(Vector3 normal, float longitude)
    {
        var latitude = MathF.Asin(normal.Y);
        var continent = MathF.Sin(longitude * 3f + MathF.Sin(latitude * 8f)) + MathF.Cos(longitude * 5f - latitude * 4f);
        if (MathF.Abs(latitude) < 1.15f && continent > 0.65f)
            return new Vector3(0.25f + 0.12f * MathF.Sin(latitude * 5f), 0.55f, 0.24f);
        var polar = MathF.Abs(normal.Y) > 0.86f;
        return polar ? new Vector3(0.72f, 0.83f, 0.91f) : new Vector3(0.08f, 0.28f + 0.08f * MathF.Sin(longitude * 9f), 0.72f);
    }

    private static Vector3 MoonColor(Vector3 normal, float longitude)
    {
        var shade = 0.4f + 0.18f * MathF.Sin(longitude * 7f) * MathF.Cos(normal.Y * 9f);
        return new Vector3(shade, shade * 1.02f, shade * 1.08f);
    }

    private static void AddSphere(List<float> vertices, Vector3 center, float radius, int slices, int stacks, float rotation, Func<Vector3, float, Vector3> colorAt, string? texture = null, Vector3? orientation = null)
    {
        for (var stack = 0; stack < stacks; stack++)
        {
            var phi0 = MathF.PI * stack / stacks;
            var phi1 = MathF.PI * (stack + 1) / stacks;
            for (var slice = 0; slice < slices; slice++)
            {
                var theta0 = 2f * MathF.PI * slice / slices;
                var theta1 = 2f * MathF.PI * (slice + 1) / slices;
                var a = SpherePoint(phi0, theta0, rotation);
                var b = SpherePoint(phi0, theta1, rotation);
                var c = SpherePoint(phi1, theta1, rotation);
                var d = SpherePoint(phi1, theta0, rotation);
                if (orientation is Vector3 euler)
                {
                    a = Rotate(a, euler);
                    b = Rotate(b, euler);
                    c = Rotate(c, euler);
                    d = Rotate(d, euler);
                }
                var uvA = new Vector2((float)slice / slices, 1f - (float)stack / stacks);
                var uvB = new Vector2((float)(slice + 1) / slices, uvA.Y);
                var uvC = new Vector2(uvB.X, 1f - (float)(stack + 1) / stacks);
                var uvD = new Vector2(uvA.X, uvC.Y);
                if (texture == null)
                {
                    AddTriangle(vertices, center + a * radius, center + b * radius, center + c * radius, colorAt(a, theta0));
                    AddTriangle(vertices, center + a * radius, center + c * radius, center + d * radius, colorAt(d, theta1));
                }
                else
                {
                    AddTexturedTriangle(vertices, center + a * radius, uvA, center + b * radius, uvB, center + c * radius, uvC, colorAt(a, theta0));
                    AddTexturedTriangle(vertices, center + a * radius, uvA, center + c * radius, uvC, center + d * radius, uvD, colorAt(d, theta1));
                }
            }

        }
    }

    private static Vector3 Rotate(Vector3 point, Vector3 euler)
    {
        const float degreesToRadians = MathF.PI / 180f;
        var rotation = Quaternion.CreateFromYawPitchRoll(
            euler.Y * degreesToRadians,
            euler.X * degreesToRadians,
            euler.Z * degreesToRadians);
        return Vector3.Transform(point, rotation);
    }

    private static Vector3 SpherePoint(float latitude, float longitude, float rotation)
    {
        var angle = longitude + rotation;
        return new Vector3(MathF.Sin(latitude) * MathF.Cos(angle), MathF.Cos(latitude), -MathF.Sin(latitude) * MathF.Sin(angle));
    }

    private static void AddOrbit(List<float> vertices, Vector3 center, float radius, Vector3 axisU, Vector3 axisV, Vector3 color)
    {
        const int steps = 96;
        const float thickness = 0.018f;
        var planeNormal = Vector3.Normalize(Vector3.Cross(axisU, axisV));
        for (var i = 0; i < steps; i++)
        {
            var a0 = 2f * MathF.PI * i / steps;
            var a1 = 2f * MathF.PI * (i + 1) / steps;
            var radial0 = MathF.Cos(a0) * axisU + MathF.Sin(a0) * axisV;
            var radial1 = MathF.Cos(a1) * axisU + MathF.Sin(a1) * axisV;
            var p0 = center + radial0 * radius;
            var p1 = center + radial1 * radius;
            var n0 = Vector3.Normalize(Vector3.Cross(planeNormal, radial0)) * thickness;
            var n1 = Vector3.Normalize(Vector3.Cross(planeNormal, radial1)) * thickness;
            AddQuad(vertices, p0 - n0, p1 - n1, p1 + n1, p0 + n0, color);
        }
    }

    private static void AddOrbit(List<float> vertices, Vector3 center, float radiusX, float radiusZ, Vector3 color)
    {
        const int steps = 96;
        const float thickness = 0.018f;
        for (var i = 0; i < steps; i++)
        {
            var a0 = 2f * MathF.PI * i / steps;
            var a1 = 2f * MathF.PI * (i + 1) / steps;
            var p0 = new Vector3(MathF.Cos(a0) * radiusX, 0, MathF.Sin(a0) * radiusZ) + center;
            var p1 = new Vector3(MathF.Cos(a1) * radiusX, 0, MathF.Sin(a1) * radiusZ) + center;
            var n0 = Vector3.Normalize(new Vector3(MathF.Cos(a0) * radiusZ, 0, MathF.Sin(a0) * radiusX)) * thickness;
            var n1 = Vector3.Normalize(new Vector3(MathF.Cos(a1) * radiusZ, 0, MathF.Sin(a1) * radiusX)) * thickness;
            AddQuad(vertices, p0 - n0, p1 - n1, p1 + n1, p0 + n0, color);
        }
    }

    private static void AddEnterprise(List<float> vertices, Vector3 center, float yaw)
    {
        var forward = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        var right = new Vector3(forward.Z, 0, -forward.X);
        var saucer = center + forward * 0.75f;
        AddSphere(vertices, saucer, 0.58f, 16, 8, 0, (_, _) => new Vector3(0.72f, 0.79f, 0.86f), "tex.jpg");
        AddBox(vertices, center + forward * 0.15f, center + forward * 1.25f, 0.13f, new Vector3(0.72f, 0.79f, 0.86f), "tex.jpg");
        AddBox(vertices, center - forward * 0.15f, center - forward * 1.15f + right * 0.74f, 0.09f, new Vector3(0.68f, 0.76f, 0.86f), "tex.jpg");
        AddBox(vertices, center - forward * 0.15f, center - forward * 1.15f - right * 0.74f, 0.09f, new Vector3(0.68f, 0.76f, 0.86f), "tex.jpg");
        AddBox(vertices, center - forward * 0.55f + right * 0.74f, center - forward * 1.45f + right * 0.74f, 0.12f, new Vector3(0.25f, 0.65f, 1f), "tex.jpg");
        AddBox(vertices, center - forward * 0.55f - right * 0.74f, center - forward * 1.45f - right * 0.74f, 0.12f, new Vector3(0.25f, 0.65f, 1f), "tex.jpg");
    }

    private static void AddBox(List<float> vertices, Vector3 start, Vector3 end, float halfWidth, Vector3 color, string? texture = null)
    {
        var forward = Vector3.Normalize(end - start);
        var side = new Vector3(-forward.Z, 0, forward.X) * halfWidth;
        var up = new Vector3(0, halfWidth * 0.35f, 0);
        var a = start - side - up;
        var b = start + side - up;
        var c = end + side + up;
        var d = end - side + up;
        AddQuad(vertices, a, b, c, d, color, texture);
        AddQuad(vertices, b, a, a + up * 2, b + up * 2, color * 0.82f, texture);
        AddQuad(vertices, d, c, c + up * 2, d + up * 2, color * 0.9f, texture);
    }

    private static void AddCube(List<float> vertices, Vector3 center, float size)
    {
        var h = size / 2f;
        var color = new Vector3(0.28f, 0.48f, 0.35f);
        var p000 = center + new Vector3(-h, -h, -h);
        var p001 = center + new Vector3(-h, -h, h);
        var p010 = center + new Vector3(-h, h, -h);
        var p011 = center + new Vector3(-h, h, h);
        var p100 = center + new Vector3(h, -h, -h);
        var p101 = center + new Vector3(h, -h, h);
        var p110 = center + new Vector3(h, h, -h);
        var p111 = center + new Vector3(h, h, h);
        AddQuad(vertices, p000, p100, p110, p010, Vector3.One, "borg.png");
        AddQuad(vertices, p101, p001, p011, p111, Vector3.One, "borg.png");
        AddQuad(vertices, p001, p000, p010, p011, Vector3.One, "borg.png");
        AddQuad(vertices, p100, p101, p111, p110, Vector3.One, "borg.png");
        AddQuad(vertices, p010, p110, p111, p011, Vector3.One, "borg.png");
        AddQuad(vertices, p001, p101, p100, p000, Vector3.One, "borg.png");
        for (var i = -1; i <= 1; i++)
        {
            var offset = i * 0.42f;
            AddQuad(vertices, center + new Vector3(h + 0.01f, -h, offset), center + new Vector3(h + 0.01f, -h, offset + 0.04f), center + new Vector3(h + 0.01f, h, offset + 0.04f), center + new Vector3(h + 0.01f, h, offset), new Vector3(0.65f, 0.78f, 0.62f));
        }
    }

    private static float[] CreateStars()
    {
        var random = new Random(7331);
        var stars = new List<float>(1200);
        for (var i = 0; i < 200; i++)
        {
            var direction = Vector3.Normalize(new Vector3((float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1)));
            var position = direction * (20f + (float)random.NextDouble() * 48f);
            var brightness = 0.55f + (float)random.NextDouble() * 0.45f;
            stars.Add(position.X);
            stars.Add(position.Y);
            stars.Add(position.Z);
            stars.Add(0.5f);
            stars.Add(0.5f);
            stars.Add(brightness);
            stars.Add(brightness);
            stars.Add(brightness);
        }
        return stars.ToArray();
    }

    private uint CreateProgram()
    {
        var mobile = DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.iOS;
        var version = mobile ? "#version 300 es\nprecision mediump float;\n" : "#version 330 core\n";
        var vertexSource = version + @"
layout (location = 0) in vec3 aPosition;
layout (location = 1) in vec2 aTexCoord;
layout (location = 2) in vec3 aColor;
uniform mat4 uView;
uniform mat4 uProjection;
out vec2 vTexCoord;
out vec3 vColor;
void main() {
    gl_Position = uProjection * uView * vec4(aPosition, 1.0);
    gl_PointSize = 2.0;
    vTexCoord = aTexCoord;
    vColor = aColor;
}";
        var fragmentSource = version + @"
uniform sampler2D uTexture;
uniform bool uUseTexture;
in vec2 vTexCoord;
in vec3 vColor;
out vec4 FragColor;
void main() {
    vec4 color = vec4(vColor, 1.0);
    FragColor = uUseTexture ? color * texture(uTexture, vTexCoord) : color;
}";
        var vertex = CompileShader(ShaderType.VertexShader, vertexSource);
        var fragment = CompileShader(ShaderType.FragmentShader, fragmentSource);
        var program = _gl.CreateProgram();
        _gl.AttachShader(program, vertex);
        _gl.AttachShader(program, fragment);
        _gl.LinkProgram(program);
        _gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out var linked);
        _gl.DetachShader(program, vertex);
        _gl.DetachShader(program, fragment);
        _gl.DeleteShader(vertex);
        _gl.DeleteShader(fragment);
        if (linked == 0)
        {
            var log = _gl.GetProgramInfoLog(program);
            _gl.DeleteProgram(program);
            throw new InvalidOperationException($"SpaceDemo shader linking failed: {log}");
        }
        return program;
    }

    private uint CompileShader(ShaderType type, string source)
    {
        var shader = _gl.CreateShader(type);
        _gl.ShaderSource(shader, source);
        _gl.CompileShader(shader);
        _gl.GetShader(shader, ShaderParameterName.CompileStatus, out var compiled);
        if (compiled != 0)
            return shader;
        var log = _gl.GetShaderInfoLog(shader);
        _gl.DeleteShader(shader);
        throw new InvalidOperationException($"SpaceDemo {type} compilation failed: {log}");
    }

    private static void AddQuad(List<float> vertices, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color, string? texture = null)
    {
        if (texture == null)
        {
            AddTriangle(vertices, a, b, c, color);
            AddTriangle(vertices, a, c, d, color);
            return;
        }

        AddTexturedTriangle(vertices, a, new Vector2(0, 0), b, new Vector2(1, 0), c, new Vector2(1, 1), color);
        AddTexturedTriangle(vertices, a, new Vector2(0, 0), c, new Vector2(1, 1), d, new Vector2(0, 1), color);
    }

    private static void AddTriangle(List<float> vertices, Vector3 a, Vector3 b, Vector3 c, Vector3 color)
    {
        AddTexturedTriangle(vertices, a, Vector2.Zero, b, Vector2.Zero, c, Vector2.Zero, color);
    }

    private static void AddTexturedTriangle(List<float> vertices, Vector3 a, Vector2 uvA, Vector3 b, Vector2 uvB, Vector3 c, Vector2 uvC, Vector3 color)
    {
        AddVertex(vertices, a, uvA, color);
        AddVertex(vertices, b, uvB, color);
        AddVertex(vertices, c, uvC, color);
    }

    private static void AddVertex(List<float> vertices, Vector3 position, Vector2 uv, Vector3 color)
    {
        vertices.Add(position.X);
        vertices.Add(position.Y);
        vertices.Add(position.Z);
        vertices.Add(uv.X);
        vertices.Add(uv.Y);
        vertices.Add(color.X);
        vertices.Add(color.Y);
        vertices.Add(color.Z);
    }

    private unsafe void LoadTextures()
    {
        foreach (var fileName in new[] { "earth.jpg", "moon.jpg", "tex.jpg", "borg.png" })
        {
            var image = LabyrinthTextureLoader.Load($"SpaceTextures/{fileName}");
            var texture = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.Texture2D, texture);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
            fixed (byte* pixels = image.Data)
                _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            _textures.Add(fileName, texture);
        }
        _gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    public void Dispose()
    {
        foreach (var texture in _textures.Values)
            _gl.DeleteTexture(texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
