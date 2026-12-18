#if ANDROID
using System.Numerics;
using Android.Opengl;
using Java.Nio;
using MauiSilkOpenGL.OpenGL;
using KhronosEglConfig = Javax.Microedition.Khronos.Egl.EGLConfig;
using KhronosGL10 = Javax.Microedition.Khronos.Opengles.IGL10;

namespace MauiSilkOpenGL.Platforms.Android;

internal sealed class SpaceDemoGlesRenderer : Java.Lang.Object, GLSurfaceView.IRenderer
{
    private readonly SpaceDemoModel _space;
    private readonly float[] _projection = new float[16];
    private readonly float[] _view = new float[16];
    private readonly float[] _viewProjection = new float[16];
    private FloatBuffer? _vertices;
    private readonly Dictionary<string, int> _textures = new(StringComparer.OrdinalIgnoreCase);
    private int _program;
    private int _positionLocation;
    private int _textureCoordinateLocation;
    private int _colorLocation;
    private int _viewProjectionLocation;
    private int _textureLocation;
    private int _useTextureLocation;
    private SpaceDemoMeshBatch[] _batches = [];
    private int _triangleVertexCount;
    private int _starVertexCount;
    private float _lastMeshTime = -1f;

    public SpaceDemoGlesRenderer(SpaceDemoModel space)
    {
        _space = space;
    }

    public void OnSurfaceCreated(KhronosGL10? gl, KhronosEglConfig? config)
    {
        GLES20.GlEnable(GLES20.GlDepthTest);
        GLES20.GlClearColor(0.005f, 0.008f, 0.025f, 1f);
        _textures.Clear();
        var vertex = LoadShader(GLES20.GlVertexShader, @"
attribute vec3 aPosition;
attribute vec2 aTexCoord;
attribute vec3 aColor;
uniform mat4 uViewProjection;
varying vec2 vTexCoord;
varying vec3 vColor;
void main() {
    gl_Position = uViewProjection * vec4(aPosition, 1.0);
    gl_PointSize = 3.0;
    vTexCoord = aTexCoord;
    vColor = aColor;
}");
        var fragment = LoadShader(GLES20.GlFragmentShader, @"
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
        GLES20.GlAttachShader(_program, vertex);
        GLES20.GlAttachShader(_program, fragment);
        GLES20.GlLinkProgram(_program);
        GLES20.GlDeleteShader(vertex);
        GLES20.GlDeleteShader(fragment);
        var linked = new int[1];
        GLES20.GlGetProgramiv(_program, GLES20.GlLinkStatus, linked, 0);
        if (linked[0] == 0)
        {
            var log = GLES20.GlGetProgramInfoLog(_program);
            GLES20.GlDeleteProgram(_program);
            throw new InvalidOperationException($"SpaceDemo OpenGL ES shader linking failed: {log}");
        }
        _positionLocation = GLES20.GlGetAttribLocation(_program, "aPosition");
        _textureCoordinateLocation = GLES20.GlGetAttribLocation(_program, "aTexCoord");
        _colorLocation = GLES20.GlGetAttribLocation(_program, "aColor");
        _viewProjectionLocation = GLES20.GlGetUniformLocation(_program, "uViewProjection");
        _textureLocation = GLES20.GlGetUniformLocation(_program, "uTexture");
        _useTextureLocation = GLES20.GlGetUniformLocation(_program, "uUseTexture");
        LoadTextures();
    }

    public void OnSurfaceChanged(KhronosGL10? gl, int width, int height)
    {
        GLES20.GlViewport(0, 0, width, height);
        var aspect = (float)width / Math.Max(height, 1);
        Matrix.FrustumM(_projection, 0, -aspect, aspect, -1, 1, 0.1f, 140f);
    }

    public void OnDrawFrame(KhronosGL10? gl)
    {
        GLES20.GlClear(GLES20.GlColorBufferBit | GLES20.GlDepthBufferBit);
        var snapshot = _space.CreateSnapshot();
        BuildMesh(snapshot);
        var yaw = snapshot.Yaw * (MathF.PI / 180f);
        var pitch = snapshot.Pitch * (MathF.PI / 180f);
        var eyeX = snapshot.Distance * MathF.Cos(pitch) * MathF.Sin(yaw);
        var eyeY = snapshot.Distance * MathF.Sin(pitch);
        var eyeZ = snapshot.Distance * MathF.Cos(pitch) * MathF.Cos(yaw);
        Matrix.SetLookAtM(_view, 0, eyeX, eyeY, eyeZ, 0, 0, 0, 0, 1, 0);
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
        GLES20.GlBindTexture(GLES20.GlTexture2d, 0);
        GLES20.GlUniform1i(_useTextureLocation, 0);
        GLES20.GlDrawArrays(GLES20.GlPoints, _triangleVertexCount, _starVertexCount);
        GLES20.GlDisableVertexAttribArray(_positionLocation);
        GLES20.GlDisableVertexAttribArray(_textureCoordinateLocation);
        GLES20.GlDisableVertexAttribArray(_colorLocation);
    }

    private void BuildMesh(SpaceDemoSnapshot snapshot)
    {
        if (_lastMeshTime >= 0 && snapshot.Time - _lastMeshTime < 1f / 30f)
            return;

        var data = new List<float>(100_000);
        var batches = new List<SpaceDemoMeshBatch>();
        var firstVertex = data.Count / 8;
        AddSphere(data, Vector3.Zero, 2f, 32, 20, snapshot.Time * 1.74533f, (_, _) => Vector3.One, "earth.jpg");
        AddBatch(batches, "earth.jpg", firstVertex, data.Count / 8);
        const float orbitRate = 0.69813f;
        var moonAngle = MathF.PI * 1.5f + snapshot.Time * orbitRate;
        var moonOrbitU = new Vector3(1f, 0.2f, 0f);
        var moonOrbitV = new Vector3(0f, 1f, -1f);
        var moon = 3f * (MathF.Cos(moonAngle) * moonOrbitU + MathF.Sin(moonAngle) * moonOrbitV);
        firstVertex = data.Count / 8;
        AddOrbit(data, Vector3.Zero, 3f, moonOrbitU, moonOrbitV, new Vector3(0.28f, 0.38f, 0.55f));
        AddBatch(batches, null, firstVertex, data.Count / 8);
        firstVertex = data.Count / 8;
        AddSphere(data, moon, 0.52f, 16, 10, 0, (_, _) => Vector3.One, "moon.jpg",
            new Vector3(95f, 30f, 90f - snapshot.Time * 5f));
        AddBatch(batches, "moon.jpg", firstVertex, data.Count / 8);
        firstVertex = data.Count / 8;
        AddOrbit(data, Vector3.Zero, 6f, 5f, new Vector3(0.32f, 0.4f, 0.56f));
        AddBatch(batches, null, firstVertex, data.Count / 8);
        var shipAngle = -snapshot.Time * 1.0472f + MathF.PI / 2f;
        var ship = new Vector3(MathF.Cos(shipAngle) * 6f, MathF.Sin(shipAngle) * 0.8f, MathF.Sin(shipAngle) * 5f);
        firstVertex = data.Count / 8;
        AddShip(data, ship, MathF.PI - shipAngle);
        AddBatch(batches, "tex.jpg", firstVertex, data.Count / 8);
        firstVertex = data.Count / 8;
        AddCube(data, new Vector3(10, 0, 4), 2f);
        AddBatch(batches, "borg.png", firstVertex, data.Count / 8);
        _triangleVertexCount = data.Count / 8;

        var random = new Random(7331);
        for (var i = 0; i < 200; i++)
        {
            var direction = Vector3.Normalize(new Vector3((float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1)));
            var position = direction * (20f + (float)random.NextDouble() * 48f);
            var brightness = 0.55f + (float)random.NextDouble() * 0.45f;
            AddVertex(data, position, new Vector3(brightness));
            data[^3] = brightness;
            data[^2] = brightness;
            data[^1] = brightness;
        }
        _starVertexCount = data.Count / 8 - _triangleVertexCount;
        _batches = batches.ToArray();
        var buffer = ByteBuffer.AllocateDirect(data.Count * sizeof(float));
        buffer.Order(ByteOrder.NativeOrder());
        _vertices = buffer.AsFloatBuffer();
        _vertices.Put(data.ToArray());
        _vertices.Position(0);
        _lastMeshTime = snapshot.Time;
    }

    private static void AddBatch(List<SpaceDemoMeshBatch> batches, string? texture, int firstVertex, int endVertex) =>
        batches.Add(new SpaceDemoMeshBatch(texture, firstVertex, endVertex - firstVertex));

    private static Vector3 EarthColor(Vector3 normal, float longitude)
    {
        var latitude = MathF.Asin(normal.Y);
        var continent = MathF.Sin(longitude * 3f + MathF.Sin(latitude * 8f)) + MathF.Cos(longitude * 5f - latitude * 4f);
        if (MathF.Abs(latitude) < 1.15f && continent > 0.65f)
            return Vector3.One;
        return Vector3.One;
    }

    private static Vector3 MoonColor(Vector3 normal, float longitude)
    {
        var shade = 0.4f + 0.18f * MathF.Sin(longitude * 7f) * MathF.Cos(normal.Y * 9f);
        return new Vector3(shade, shade * 1.02f, shade * 1.08f);
    }

    private static void AddSphere(List<float> data, Vector3 center, float radius, int slices, int stacks, float rotation, Func<Vector3, float, Vector3> colorAt, string? texture = null, Vector3? orientation = null)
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
                    AddTriangle(data, center + a * radius, center + b * radius, center + c * radius, colorAt(a, theta0));
                    AddTriangle(data, center + a * radius, center + c * radius, center + d * radius, colorAt(d, theta1));
                }
                else
                {
                    AddTexturedTriangle(data, center + a * radius, uvA, center + b * radius, uvB, center + c * radius, uvC, colorAt(a, theta0));
                    AddTexturedTriangle(data, center + a * radius, uvA, center + c * radius, uvC, center + d * radius, uvD, colorAt(d, theta1));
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

    private static void AddOrbit(List<float> data, Vector3 center, float radiusX, float radiusZ, Vector3 color)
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
            AddQuad(data, p0 - n0, p1 - n1, p1 + n1, p0 + n0, color);
        }

    }

    private static void AddOrbit(List<float> data, Vector3 center, float radius, Vector3 axisU, Vector3 axisV, Vector3 color)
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
            AddQuad(data, p0 - n0, p1 - n1, p1 + n1, p0 + n0, color);
        }
    }

    private static void AddShip(List<float> data, Vector3 center, float yaw)
    {
        var forward = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        var right = new Vector3(forward.Z, 0, -forward.X);
        AddSphere(data, center + forward * 0.75f, 0.58f, 16, 8, 0, (_, _) => Vector3.One, "tex.jpg");
        AddBox(data, center + forward * 0.15f, center + forward * 1.25f, 0.13f, new Vector3(0.72f, 0.79f, 0.86f), "tex.jpg");
        AddBox(data, center - forward * 0.15f, center - forward * 1.15f + right * 0.74f, 0.09f, new Vector3(0.68f, 0.76f, 0.86f), "tex.jpg");
        AddBox(data, center - forward * 0.15f, center - forward * 1.15f - right * 0.74f, 0.09f, new Vector3(0.68f, 0.76f, 0.86f), "tex.jpg");
        AddBox(data, center - forward * 0.55f + right * 0.74f, center - forward * 1.45f + right * 0.74f, 0.12f, new Vector3(0.25f, 0.65f, 1f), "tex.jpg");
        AddBox(data, center - forward * 0.55f - right * 0.74f, center - forward * 1.45f - right * 0.74f, 0.12f, new Vector3(0.25f, 0.65f, 1f), "tex.jpg");
    }

    private static void AddBox(List<float> data, Vector3 start, Vector3 end, float halfWidth, Vector3 color, string? texture = null)
    {
        var forward = Vector3.Normalize(end - start);
        var side = new Vector3(-forward.Z, 0, forward.X) * halfWidth;
        var up = new Vector3(0, halfWidth * 0.35f, 0);
        var a = start - side - up;
        var b = start + side - up;
        var c = end + side + up;
        var d = end - side + up;
        AddQuad(data, a, b, c, d, color, texture);
        AddQuad(data, b, a, a + up * 2, b + up * 2, color * 0.82f, texture);
        AddQuad(data, d, c, c + up * 2, d + up * 2, color * 0.9f, texture);
    }

    private static void AddCube(List<float> data, Vector3 center, float size)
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
        AddQuad(data, p000, p100, p110, p010, Vector3.One, "borg.png");
        AddQuad(data, p101, p001, p011, p111, Vector3.One, "borg.png");
        AddQuad(data, p001, p000, p010, p011, Vector3.One, "borg.png");
        AddQuad(data, p100, p101, p111, p110, Vector3.One, "borg.png");
        AddQuad(data, p010, p110, p111, p011, Vector3.One, "borg.png");
        AddQuad(data, p001, p101, p100, p000, Vector3.One, "borg.png");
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
        throw new InvalidOperationException($"SpaceDemo OpenGL ES shader compilation failed: {log}");
    }

    private static void AddQuad(List<float> data, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color)
    {
        AddTriangle(data, a, b, c, color);
        AddTriangle(data, a, c, d, color);
    }

    private static void AddQuad(List<float> data, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color, string? texture)
    {
        AddTexturedTriangle(data, a, new Vector2(0, 0), b, new Vector2(1, 0), c, new Vector2(1, 1), color);
        AddTexturedTriangle(data, a, new Vector2(0, 0), c, new Vector2(1, 1), d, new Vector2(0, 1), color);
    }

    private static void AddTriangle(List<float> data, Vector3 a, Vector3 b, Vector3 c, Vector3 color)
    {
        AddTexturedTriangle(data, a, Vector2.Zero, b, Vector2.Zero, c, Vector2.Zero, color);
    }

    private static void AddTexturedTriangle(List<float> data, Vector3 a, Vector2 uvA, Vector3 b, Vector2 uvB, Vector3 c, Vector2 uvC, Vector3 color)
    {
        AddVertex(data, a, uvA, color);
        AddVertex(data, b, uvB, color);
        AddVertex(data, c, uvC, color);
    }

    private static void AddVertex(List<float> data, Vector3 position, Vector3 color) =>
        AddVertex(data, position, Vector2.Zero, color);

    private static void AddVertex(List<float> data, Vector3 position, Vector2 uv, Vector3 color)
    {
        data.Add(position.X);
        data.Add(position.Y);
        data.Add(position.Z);
        data.Add(uv.X);
        data.Add(uv.Y);
        data.Add(color.X);
        data.Add(color.Y);
        data.Add(color.Z);
    }

    private void LoadTextures()
    {
        foreach (var fileName in new[] { "earth.jpg", "moon.jpg", "tex.jpg", "borg.png" })
        {
            var image = LabyrinthTextureLoader.Load($"SpaceTextures/{fileName}");
            var textureIds = new int[1];
            GLES20.GlGenTextures(1, textureIds, 0);
            var texture = textureIds[0];
            GLES20.GlBindTexture(GLES20.GlTexture2d, texture);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMinFilter, GLES20.GlLinear);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMagFilter, GLES20.GlLinear);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapS, GLES20.GlClampToEdge);
            GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapT, GLES20.GlClampToEdge);
            var pixels = ByteBuffer.AllocateDirect(image.Data.Length);
            pixels.Put(image.Data);
            pixels.Position(0);
            GLES20.GlTexImage2D(
                GLES20.GlTexture2d, 0, GLES20.GlRgba, image.Width, image.Height, 0,
                GLES20.GlRgba, GLES20.GlUnsignedByte, pixels);
            _textures.Add(fileName, texture);
        }
        GLES20.GlBindTexture(GLES20.GlTexture2d, 0);
    }
}
#endif
