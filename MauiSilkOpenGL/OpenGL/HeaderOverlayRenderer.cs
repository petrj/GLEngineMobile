using System.Globalization;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using ISilkWindow = Silk.NET.Windowing.IWindow;

namespace MauiSilkOpenGL.OpenGL;

internal enum OverlayControlButton
{
    None = 0,
    Forward = 1,
    Backward = 2,
    Left = 3,
    Right = 4
}

internal sealed unsafe class HeaderOverlayRenderer : IDisposable
{
    private const int FloatsPerVertex = 8; // x, y, u, v, r, g, b, a
    private const int RegularWeight = 0;
    private const int SemiboldWeight = 1;
    private const float ButtonSizeLogical = 56f;
    private const float ButtonGapLogical = 10f;
    private const float ButtonMarginLogical = 20f;

    private readonly record struct GlyphInfo(float U0, float V0, float U1, float V1, float Width, float Height, float Advance);
    private readonly record struct ButtonRect(OverlayControlButton Button, float X, float Y, float Size);

    private readonly GL _gl;
    private readonly uint _program;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _fontTexture;
    private readonly int _viewportLocation;
    private readonly int _textureLocation;
    private readonly int _useTextureLocation;
    private readonly float _lineHeight;
    private readonly float _baseFontSize;
    private readonly Dictionary<(int Weight, char Char), GlyphInfo> _glyphs = new();
    private readonly List<float> _rectVertices = new(6 * FloatsPerVertex * 2);
    private readonly List<float> _textVertices = new(6 * FloatsPerVertex * 128);

    public HeaderOverlayRenderer(GL gl)
    {
        _gl = gl;
        (_fontTexture, _lineHeight, _baseFontSize) = LoadFontAtlas();
        _program = CreateProgram();
        _viewportLocation = _gl.GetUniformLocation(_program, "uViewport");
        _textureLocation = _gl.GetUniformLocation(_program, "uTexture");
        _useTextureLocation = _gl.GetUniformLocation(_program, "uUseTexture");

        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);

        const uint stride = FloatsPerVertex * sizeof(float);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, stride, (void*)(2 * sizeof(float)));
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, stride, (void*)(4 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);

        _gl.BindVertexArray(0);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
    }

    public OverlayControlButton HitTest(
        ISilkWindow window,
        float windowX,
        float windowY,
        bool showOnScreenControls = true)
    {
        if (!showOnScreenControls)
            return OverlayControlButton.None;

        var width = (float)window.Size.X;
        var height = (float)window.Size.Y;
        if (width <= 0 || height <= 0)
            return OverlayControlButton.None;

        foreach (var rect in GetButtonRects(width, height, scale: 1f))
        {
            if (windowX >= rect.X && windowX <= rect.X + rect.Size &&
                windowY >= rect.Y && windowY <= rect.Y + rect.Size)
            {
                return rect.Button;
            }
        }

        return OverlayControlButton.None;
    }

    public void Render(
        ISilkWindow window,
        GameSceneMode sceneMode,
        LabyrinthGame game,
        OverlayControlButton activeButton = OverlayControlButton.None,
        bool showOnScreenControls = true)
    {
        var size = window.FramebufferSize;
        if (size.X <= 0 || size.Y <= 0)
            return;

        var width = (float)size.X;
        var height = (float)size.Y;
        var dpiScale = window.Size.Y > 0 ? Math.Clamp(height / window.Size.Y, 1f, 3f) : 1f;

        var isSpace = sceneMode == GameSceneMode.SpaceDemo;
        var objective = isSpace
            ? LocalizationManager.GetString("EnterpriseInOrbit")
            : LocalizationManager.GetString(
                "LevelFormat",
                game.Level,
                game.Collected,
                game.DiamondGoal,
                game.ExitUnlocked
                    ? LocalizationManager.GetString("ExitUnlocked")
                    : LocalizationManager.GetString("CollectDiamonds"));
        var objectiveColor = !isSpace && game.ExitUnlocked
            ? new Vector4(74f / 255f, 222f / 255f, 128f / 255f, 1f)
            : new Vector4(1f, 1f, 1f, 1f);

        var padX = 20f * dpiScale;
        var padTop = 12f * dpiScale;
        var padBottom = 12f * dpiScale;
        var gap1 = 2f * dpiScale;
        var gap2 = 4f * dpiScale;

        var objectiveScale = (14.5f * dpiScale) / _baseFontSize;

        var objectiveLineH = _lineHeight * objectiveScale;
        var bannerHeight = isSpace
            ? padTop + _lineHeight * (22f * dpiScale / _baseFontSize) + gap1 +
                _lineHeight * (13.5f * dpiScale / _baseFontSize) + gap2 + objectiveLineH + padBottom
            : padTop + objectiveLineH + padBottom;

        _rectVertices.Clear();
        _textVertices.Clear();

        // Dark slate semi-transparent header banner.
        AddRect(_rectVertices, 0f, 0f, width, bannerHeight, new Vector4(15f / 255f, 23f / 255f, 42f / 255f, 0.78f));
        AddRect(_rectVertices, 0f, bannerHeight - dpiScale, width, dpiScale, new Vector4(148f / 255f, 163f / 255f, 184f / 255f, 0.30f));

        var cursorY = padTop;
        if (isSpace)
        {
            var titleScale = (22f * dpiScale) / _baseFontSize;
            var subtitleScale = (13.5f * dpiScale) / _baseFontSize;
            AddText(LocalizationManager.GetString("StartSpaceDemo"), SemiboldWeight, padX, cursorY, titleScale, new Vector4(1f, 1f, 1f, 1f));
            cursorY += _lineHeight * titleScale + gap1;
            AddText("Earth, Moon, Enterprise and Borg cube", RegularWeight, padX, cursorY, subtitleScale, new Vector4(148f / 255f, 163f / 255f, 184f / 255f, 1f));
            cursorY += _lineHeight * subtitleScale + gap2;
        }
        AddText(objective, SemiboldWeight, padX, cursorY, objectiveScale, objectiveColor);

        // Corner touch/click controls (bottom-left: Forward/Backward; bottom-right: Left/Right)
        if (showOnScreenControls)
        {
            foreach (var rect in GetButtonRects(width, height, dpiScale))
            {
                AddTechButton(_rectVertices, rect, rect.Button == activeButton, dpiScale);
            }
        }

        var depthWasEnabled = _gl.IsEnabled(EnableCap.DepthTest);
        var blendWasEnabled = _gl.IsEnabled(EnableCap.Blend);
        var cullWasEnabled = _gl.IsEnabled(EnableCap.CullFace);

        _gl.Disable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        _gl.UseProgram(_program);
        _gl.Uniform2(_viewportLocation, width, height);
        _gl.Uniform1(_textureLocation, 0);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);

        // Draw banner background
        _gl.Uniform1(_useTextureLocation, 0);
        DrawVertices(_rectVertices);

        // Draw anti-aliased text glyphs
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _fontTexture);
        _gl.Uniform1(_useTextureLocation, 1);
        DrawVertices(_textVertices);

        _gl.BindTexture(TextureTarget.Texture2D, 0);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
        _gl.BindVertexArray(0);
        _gl.UseProgram(0);

        if (depthWasEnabled) _gl.Enable(EnableCap.DepthTest);
        if (!blendWasEnabled) _gl.Disable(EnableCap.Blend);
        if (cullWasEnabled) _gl.Enable(EnableCap.CullFace);
    }

    private void DrawVertices(List<float> vertices)
    {
        if (vertices.Count == 0)
            return;

        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vertices);
        fixed (float* data = span)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(span.Length * sizeof(float)), data, BufferUsageARB.StreamDraw);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(vertices.Count / FloatsPerVertex));
    }

    private void AddText(string text, int weight, float x, float y, float scale, Vector4 color)
    {
        var penX = x;
        foreach (var ch in text)
        {
            if (!_glyphs.TryGetValue((weight, ch), out var glyph) &&
                !_glyphs.TryGetValue((weight, '?'), out glyph))
            {
                continue;
            }

            if (ch != ' ')
            {
                // Account for the 1px horizontal inset used when baking glyphs into the atlas
                var x0 = penX - scale;
                var y0 = y;
                var x1 = x0 + glyph.Width * scale;
                var y1 = y0 + glyph.Height * scale;
                AddTexturedRect(_textVertices, x0, y0, x1, y1, glyph.U0, glyph.V0, glyph.U1, glyph.V1, color);
            }

            penX += glyph.Advance * scale;
        }
    }

    private static ButtonRect[] GetButtonRects(float width, float height, float scale)
    {
        var size = ButtonSizeLogical * scale;
        var gap = ButtonGapLogical * scale;
        var margin = ButtonMarginLogical * scale;

        var leftX = margin;
        var bottomY = height - margin - size;

        var rightX = width - margin - size;
        return
        [
            new ButtonRect(OverlayControlButton.Forward, leftX, bottomY - size - gap, size),
            new ButtonRect(OverlayControlButton.Backward, leftX, bottomY, size),
            new ButtonRect(OverlayControlButton.Left, rightX - size - gap, bottomY, size),
            new ButtonRect(OverlayControlButton.Right, rightX, bottomY, size)
        ];
    }

    private static void AddTechButton(List<float> vertices, ButtonRect rect, bool pressed, float scale)
    {
        var frameColor = pressed
            ? new Vector4(94f / 255f, 234f / 255f, 212f / 255f, 0.96f)
            : new Vector4(34f / 255f, 211f / 255f, 238f / 255f, 0.72f);
        var surfaceColor = pressed
            ? new Vector4(8f / 255f, 95f / 255f, 120f / 255f, 0.92f)
            : new Vector4(7f / 255f, 20f / 255f, 34f / 255f, 0.88f);
        var insetColor = pressed
            ? new Vector4(13f / 255f, 116f / 255f, 139f / 255f, 0.88f)
            : new Vector4(13f / 255f, 38f / 255f, 52f / 255f, 0.80f);

        AddOctagon(vertices, rect.X, rect.Y, rect.Size, frameColor, scale * 7f);

        var surfaceInset = 2.5f * scale;
        AddOctagon(
            vertices,
            rect.X + surfaceInset,
            rect.Y + surfaceInset,
            rect.Size - surfaceInset * 2f,
            surfaceColor,
            scale * 6f);

        var innerInset = 6f * scale;
        AddOctagon(
            vertices,
            rect.X + innerInset,
            rect.Y + innerInset,
            rect.Size - innerInset * 2f,
            insetColor,
            scale * 5f);

        var arrowColor = new Vector4(207f / 255f, 250f / 255f, 254f / 255f, 1f);
        AddArrow(vertices, rect, arrowColor);
    }

    private static void AddOctagon(List<float> vertices, float x, float y, float size, Vector4 color, float cornerCut)
    {
        var cut = MathF.Min(cornerCut, size * 0.3f);
        Span<Vector2> points =
        [
            new Vector2(x + cut, y),
            new Vector2(x + size - cut, y),
            new Vector2(x + size, y + cut),
            new Vector2(x + size, y + size - cut),
            new Vector2(x + size - cut, y + size),
            new Vector2(x + cut, y + size),
            new Vector2(x, y + size - cut),
            new Vector2(x, y + cut)
        ];
        var center = new Vector2(x + size * 0.5f, y + size * 0.5f);

        for (var index = 0; index < points.Length; index++)
        {
            var next = (index + 1) % points.Length;
            AddVertex(vertices, center.X, center.Y, 0f, 0f, color);
            AddVertex(vertices, points[index].X, points[index].Y, 0f, 0f, color);
            AddVertex(vertices, points[next].X, points[next].Y, 0f, 0f, color);
        }
    }

    private static void AddArrow(List<float> vertices, ButtonRect rect, Vector4 color)
    {
        var cx = rect.X + rect.Size * 0.5f;
        var cy = rect.Y + rect.Size * 0.5f;
        var r = rect.Size * 0.22f;

        Vector2 a, b, c;
        switch (rect.Button)
        {
            case OverlayControlButton.Forward:
                a = new Vector2(cx, cy - r);
                b = new Vector2(cx + r, cy + r * 0.85f);
                c = new Vector2(cx - r, cy + r * 0.85f);
                break;
            case OverlayControlButton.Backward:
                a = new Vector2(cx, cy + r);
                b = new Vector2(cx - r, cy - r * 0.85f);
                c = new Vector2(cx + r, cy - r * 0.85f);
                break;
            case OverlayControlButton.Left:
                a = new Vector2(cx - r, cy);
                b = new Vector2(cx + r * 0.85f, cy - r);
                c = new Vector2(cx + r * 0.85f, cy + r);
                break;
            default:
                a = new Vector2(cx + r, cy);
                b = new Vector2(cx - r * 0.85f, cy + r);
                c = new Vector2(cx - r * 0.85f, cy - r);
                break;
        }

        AddVertex(vertices, a.X, a.Y, 0f, 0f, color);
        AddVertex(vertices, b.X, b.Y, 0f, 0f, color);
        AddVertex(vertices, c.X, c.Y, 0f, 0f, color);
    }

    private static void AddRect(List<float> vertices, float x, float y, float w, float h, Vector4 color)
    {
        AddTexturedRect(vertices, x, y, x + w, y + h, 0f, 0f, 1f, 1f, color);
    }

    private static void AddTexturedRect(
        List<float> vertices,
        float x0, float y0, float x1, float y1,
        float u0, float v0, float u1, float v1,
        Vector4 color)
    {
        AddVertex(vertices, x0, y0, u0, v0, color);
        AddVertex(vertices, x1, y0, u1, v0, color);
        AddVertex(vertices, x1, y1, u1, v1, color);

        AddVertex(vertices, x0, y0, u0, v0, color);
        AddVertex(vertices, x1, y1, u1, v1, color);
        AddVertex(vertices, x0, y1, u0, v1, color);
    }

    private static void AddVertex(List<float> vertices, float x, float y, float u, float v, Vector4 color)
    {
        vertices.Add(x);
        vertices.Add(y);
        vertices.Add(u);
        vertices.Add(v);
        vertices.Add(color.X);
        vertices.Add(color.Y);
        vertices.Add(color.Z);
        vertices.Add(color.W);
    }

    private (uint Texture, float LineHeight, float BaseFontSize) LoadFontAtlas()
    {
        using var metricsStream = FileSystem.OpenAppPackageFileAsync("Fonts/overlay_font.txt").GetAwaiter().GetResult();
        using var reader = new StreamReader(metricsStream);

        var headerLine = reader.ReadLine() ?? throw new InvalidOperationException("Font atlas metrics file is empty.");
        var header = headerLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var atlasWidth = float.Parse(header[0], CultureInfo.InvariantCulture);
        var atlasHeight = float.Parse(header[1], CultureInfo.InvariantCulture);
        var lineHeight = float.Parse(header[2], CultureInfo.InvariantCulture);
        var baseFontSize = float.Parse(header[3], CultureInfo.InvariantCulture);

        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var weight = int.Parse(parts[0], CultureInfo.InvariantCulture);
            var charCode = int.Parse(parts[1], CultureInfo.InvariantCulture);
            var gx = float.Parse(parts[2], CultureInfo.InvariantCulture);
            var gy = float.Parse(parts[3], CultureInfo.InvariantCulture);
            var gw = float.Parse(parts[4], CultureInfo.InvariantCulture);
            var gh = float.Parse(parts[5], CultureInfo.InvariantCulture);
            var advance = float.Parse(parts[6], CultureInfo.InvariantCulture);

            _glyphs[(weight, (char)charCode)] = new GlyphInfo(
                gx / atlasWidth,
                gy / atlasHeight,
                (gx + gw) / atlasWidth,
                (gy + gh) / atlasHeight,
                gw,
                gh,
                advance);
        }

        // Load PNG without vertical flip so UV (0,0) matches top-left pixel coordinates in overlay_font.txt
        using var imageStream = FileSystem.OpenAppPackageFileAsync("Fonts/overlay_font.png").GetAwaiter().GetResult();
        var image = LabyrinthTextureLoader.LoadImage(imageStream);

        var texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        fixed (byte* pixels = image.Data)
            _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
        _gl.BindTexture(TextureTarget.Texture2D, 0);

        return (texture, lineHeight, baseFontSize);
    }

    private uint CreateProgram()
    {
        var isMobile = DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.iOS;
        var version = isMobile ? "#version 300 es\nprecision mediump float;\n" : "#version 330 core\n";
        var vertexSource = version + @"
layout (location = 0) in vec2 aPos;
layout (location = 1) in vec2 aUv;
layout (location = 2) in vec4 aColor;
uniform vec2 uViewport;
out vec2 vUv;
out vec4 vColor;
void main()
{
    vec2 ndc = vec2((aPos.x / uViewport.x) * 2.0 - 1.0, 1.0 - (aPos.y / uViewport.y) * 2.0);
    gl_Position = vec4(ndc, 0.0, 1.0);
    vUv = aUv;
    vColor = aColor;
}";
        var fragmentSource = version + @"
uniform sampler2D uTexture;
uniform bool uUseTexture;
in vec2 vUv;
in vec4 vColor;
out vec4 FragColor;
void main()
{
    if (uUseTexture)
    {
        float alpha = texture(uTexture, vUv).a;
        FragColor = vec4(vColor.rgb, vColor.a * alpha);
    }
    else
    {
        FragColor = vColor;
    }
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
            throw new InvalidOperationException($"Header overlay shader linking failed: {log}");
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
        throw new InvalidOperationException($"Header overlay {type} compilation failed: {log}");
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_fontTexture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
    }
}
