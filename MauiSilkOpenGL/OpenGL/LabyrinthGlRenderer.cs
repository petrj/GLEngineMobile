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
    private readonly uint _alienVao;
    private readonly uint _alienVbo;
    private readonly uint _alienVertexCount;
    private readonly uint _alienLeftArmVao;
    private readonly uint _alienLeftArmVbo;
    private readonly uint _alienLeftArmVertexCount;
    private readonly uint _alienRightArmVao;
    private readonly uint _alienRightArmVbo;
    private readonly uint _alienRightArmVertexCount;
    private readonly uint _mechanicSpiderVao;
    private readonly uint _mechanicSpiderVbo;
    private readonly uint _mechanicSpiderVertexCount;
    private readonly uint _mechanicSpiderCableVao;
    private readonly uint _mechanicSpiderCableVbo;
    private readonly uint _mechanicSpiderCableVertexCount;
    private readonly uint _beamVao;
    private readonly uint _beamVbo;
    private readonly uint _beamVertexCount;
    private readonly uint _ringVao;
    private readonly uint _ringVbo;
    private readonly uint _ringVertexCount;
    private readonly uint _arrivalFadeVao;
    private readonly uint _arrivalFadeVbo;
    private readonly uint _program;
    private readonly int _modelLocation;
    private readonly int _viewLocation;
    private readonly int _projectionLocation;
    private readonly int _textureLocation;
    private readonly int _useTextureLocation;
    private readonly int _alphaLocation;
    private readonly int _tintLocation;
    private readonly Dictionary<string, uint> _textures = new(StringComparer.OrdinalIgnoreCase);
    private int _meshRevision = -1;
    private LabyrinthMeshBatch[] _batches = [];
    private double _lastElapsedSeconds;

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
        _alphaLocation = _gl.GetUniformLocation(_program, "uAlpha");
        _tintLocation = _gl.GetUniformLocation(_program, "uTint");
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

        var alienVertices = LabyrinthMesh.BuildAlienBodyVertices();
        _alienVertexCount = (uint)(alienVertices.Length / 8);
        _alienVao = _gl.GenVertexArray();
        _alienVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_alienVao, _alienVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _alienVbo);
        fixed (float* data = alienVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(alienVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var alienLeftArmVertices = LabyrinthMesh.BuildAlienArmVertices(-1f);
        _alienLeftArmVertexCount = (uint)(alienLeftArmVertices.Length / 8);
        _alienLeftArmVao = _gl.GenVertexArray();
        _alienLeftArmVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_alienLeftArmVao, _alienLeftArmVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _alienLeftArmVbo);
        fixed (float* data = alienLeftArmVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(alienLeftArmVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var alienRightArmVertices = LabyrinthMesh.BuildAlienArmVertices(1f);
        _alienRightArmVertexCount = (uint)(alienRightArmVertices.Length / 8);
        _alienRightArmVao = _gl.GenVertexArray();
        _alienRightArmVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_alienRightArmVao, _alienRightArmVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _alienRightArmVbo);
        fixed (float* data = alienRightArmVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(alienRightArmVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var mechanicSpiderVertices = LabyrinthMesh.BuildMechanicSpiderVertices();
        _mechanicSpiderVertexCount = (uint)(mechanicSpiderVertices.Length / 8);
        _mechanicSpiderVao = _gl.GenVertexArray();
        _mechanicSpiderVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_mechanicSpiderVao, _mechanicSpiderVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _mechanicSpiderVbo);
        fixed (float* data = mechanicSpiderVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mechanicSpiderVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var mechanicSpiderCableVertices = LabyrinthMesh.BuildMechanicSpiderCableVertices();
        _mechanicSpiderCableVertexCount = (uint)(mechanicSpiderCableVertices.Length / 8);
        _mechanicSpiderCableVao = _gl.GenVertexArray();
        _mechanicSpiderCableVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_mechanicSpiderCableVao, _mechanicSpiderCableVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _mechanicSpiderCableVbo);
        fixed (float* data = mechanicSpiderCableVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mechanicSpiderCableVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var beamVertices = LabyrinthMesh.BuildTeleportBeamVertices();
        _beamVertexCount = (uint)(beamVertices.Length / 8);
        _beamVao = _gl.GenVertexArray();
        _beamVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_beamVao, _beamVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _beamVbo);
        fixed (float* data = beamVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(beamVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var ringVertices = LabyrinthMesh.BuildTeleportRingVertices();
        _ringVertexCount = (uint)(ringVertices.Length / 8);
        _ringVao = _gl.GenVertexArray();
        _ringVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_ringVao, _ringVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _ringVbo);
        fixed (float* data = ringVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(ringVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);

        var arrivalFadeVertices = new float[]
        {
            -1f, -1f, 0f, 0f, 0f, 1f, 1f, 1f,
             1f, -1f, 0f, 1f, 0f, 1f, 1f, 1f,
             1f,  1f, 0f, 1f, 1f, 1f, 1f, 1f,
            -1f, -1f, 0f, 0f, 0f, 1f, 1f, 1f,
             1f,  1f, 0f, 1f, 1f, 1f, 1f, 1f,
            -1f,  1f, 0f, 0f, 1f, 1f, 1f, 1f
        };
        _arrivalFadeVao = _gl.GenVertexArray();
        _arrivalFadeVbo = _gl.GenBuffer();
        ConfigureVertexLayout(_arrivalFadeVao, _arrivalFadeVbo);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _arrivalFadeVbo);
        fixed (float* data = arrivalFadeVertices)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(arrivalFadeVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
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
        var elapsedSeconds = _clock.Elapsed.TotalSeconds;
        var dt = (float)(elapsedSeconds - _lastElapsedSeconds);
        _lastElapsedSeconds = elapsedSeconds;
        _game.Update(dt);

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
        _gl.Uniform1(_alphaLocation, 1f);
        _gl.Uniform3(_tintLocation, 1f, 1f, 1f);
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
            var elapsed = (float)elapsedSeconds;
            var diamondTexture = snapshot.DiamondColor == DiamondColor.Blue ? "blue0.jpg" : "diamond_gray";
            var diamondTint = LabyrinthMesh.GetDiamondTint(snapshot.DiamondColor);
            _gl.BindVertexArray(_diamondVao);
            _gl.Uniform1(_useTextureLocation, 1);
            _gl.Uniform3(_tintLocation, diamondTint.X, diamondTint.Y, diamondTint.Z);
            _gl.BindTexture(TextureTarget.Texture2D, _textures[diamondTexture]);
            foreach (var cell in snapshot.Diamonds)
            {
                var phase = cell.X * 1.1f + cell.Z * 1.7f;
                var model = Matrix4x4.CreateRotationY(elapsed * DiamondSpinSpeed + phase)
                    * Matrix4x4.CreateTranslation(cell.X * TileSize, LabyrinthMesh.DiamondHeight, cell.Z * TileSize);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&model);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _diamondVertexCount);
            }
            _gl.Uniform3(_tintLocation, 1f, 1f, 1f);
        }

        if (snapshot.Aliens.Length > 0 || snapshot.MechanicSpiders.Length > 0 || snapshot.IsLevelTransferActive ||
            snapshot.IsAlienHitPending || snapshot.IsLevelArrivalActive)
        {
            var elapsed = (float)elapsedSeconds;
            var hasBeam = snapshot.IsLevelTransferActive || snapshot.IsAlienHitPending || snapshot.IsLevelArrivalActive;

            _gl.Uniform1(_useTextureLocation, 0);
            _gl.Enable(EnableCap.Blend);
            _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

            foreach (var alien in snapshot.Aliens)
            {
                var phase = alien.Position.X * 1.7f + alien.Position.Y * 2.3f;
                var bob = MathF.Sin(elapsed * 2.6f + phase) * 0.03f * Math.Min(alien.ScaleXZ, 1f);
                var isTransitioning = alien.BeamIntensity > 0.01f;
                if (isTransitioning)
                    hasBeam = true;

                var flicker = isTransitioning
                    ? Math.Clamp(0.62f + 0.38f * MathF.Sin(elapsed * 46f + phase) * MathF.Cos(elapsed * 29f + phase), 0.22f, 1f)
                    : 1f;
                var alienAlpha = Math.Clamp(alien.Alpha * flicker, 0f, 1f);
                var tint = LabyrinthMesh.GetAlienTint(alien.Color);

                var alienModel = Matrix4x4.CreateScale(alien.ScaleXZ, alien.ScaleY, alien.ScaleXZ)
                    * Matrix4x4.CreateRotationY(alien.Yaw)
                    * Matrix4x4.CreateTranslation(alien.Position.X, alien.HeightOffset + bob, alien.Position.Y);
                _gl.Uniform1(_alphaLocation, alienAlpha);
                _gl.Uniform3(_tintLocation, tint.X, tint.Y, tint.Z);

                _gl.BindVertexArray(_alienVao);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&alienModel);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _alienVertexCount);

                // Each arm independently reaches randomly toward the player with a subtle organic sway
                var rightSway = 0.06f * MathF.Sin(elapsed * 2.1f + phase);
                var rightArmModel = Matrix4x4.CreateRotationZ(rightSway)
                    * Matrix4x4.CreateRotationX(-alien.RightArmAngle)
                    * Matrix4x4.CreateTranslation(LabyrinthMesh.AlienRightShoulder)
                    * alienModel;
                _gl.BindVertexArray(_alienRightArmVao);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&rightArmModel);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _alienRightArmVertexCount);

                var leftSway = -0.05f * MathF.Sin(elapsed * 1.8f + phase + 0.8f);
                var leftArmModel = Matrix4x4.CreateRotationZ(leftSway)
                    * Matrix4x4.CreateRotationX(-alien.LeftArmAngle)
                    * Matrix4x4.CreateTranslation(LabyrinthMesh.AlienLeftShoulder)
                    * alienModel;
                _gl.BindVertexArray(_alienLeftArmVao);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&leftArmModel);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _alienLeftArmVertexCount);
            }

            _gl.Uniform1(_alphaLocation, 1f);
            _gl.Uniform3(_tintLocation, 1f, 1f, 1f);
            foreach (var spider in snapshot.MechanicSpiders)
            {
                var cableStartY = spider.Height + LabyrinthMesh.MechanicSpiderCableAnchorHeight;
                var cableLength = MathF.Max(0f, LabyrinthMesh.CeilingHeight - cableStartY);
                var cableModel = Matrix4x4.CreateScale(1f, cableLength, 1f)
                    * Matrix4x4.CreateTranslation(spider.Position.X, cableStartY, spider.Position.Y);
                _gl.BindVertexArray(_mechanicSpiderCableVao);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&cableModel);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _mechanicSpiderCableVertexCount);

                var spiderModel = Matrix4x4.CreateRotationY(spider.Yaw)
                    * Matrix4x4.CreateTranslation(spider.Position.X, spider.Height, spider.Position.Y);
                _gl.BindVertexArray(_mechanicSpiderVao);
                _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&spiderModel);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, _mechanicSpiderVertexCount);
            }

            _gl.Uniform3(_tintLocation, 1f, 1f, 1f);

            if (hasBeam)
            {
                _gl.DepthMask(false);
                _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);

                _gl.BindVertexArray(_beamVao);
                foreach (var alien in snapshot.Aliens)
                {
                    if (alien.BeamIntensity <= 0.01f)
                        continue;

                    var beamScaleXZ = 0.72f + 0.45f * alien.BeamIntensity;
                    var beamModel = Matrix4x4.CreateScale(beamScaleXZ, 1f, beamScaleXZ)
                        * Matrix4x4.CreateRotationY(elapsed * 2.2f + alien.Position.X)
                        * Matrix4x4.CreateTranslation(alien.Position.X, 0f, alien.Position.Y);
                    _gl.Uniform1(_alphaLocation, alien.BeamIntensity * 0.34f);
                    _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&beamModel);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, _beamVertexCount);
                }

                _gl.BindVertexArray(_ringVao);
                foreach (var alien in snapshot.Aliens)
                {
                    if (alien.BeamIntensity <= 0.01f)
                        continue;

                    var sweep = alien.IsAppearing ? alien.EffectProgress : 1f - alien.EffectProgress;
                    var y1 = 0.08f + sweep * 1.92f;
                    var y2 = 2.00f - sweep * 1.92f;
                    var rScale1 = 0.80f + 0.40f * alien.BeamIntensity;
                    var rScale2 = 1.05f + 0.28f * alien.BeamIntensity;
                    _gl.Uniform1(_alphaLocation, alien.BeamIntensity * 0.85f);

                    var ring1 = Matrix4x4.CreateScale(rScale1, 1f, rScale1)
                        * Matrix4x4.CreateTranslation(alien.Position.X, y1, alien.Position.Y);
                    _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&ring1);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, _ringVertexCount);

                    var ring2 = Matrix4x4.CreateScale(rScale2, 1f, rScale2)
                        * Matrix4x4.CreateTranslation(alien.Position.X, y2, alien.Position.Y);
                    _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&ring2);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, _ringVertexCount);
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
                    var beamModel = Matrix4x4.CreateRotationY(elapsed * 2.2f + effectX)
                        * Matrix4x4.CreateTranslation(effectX, 0f, effectZ);
                    _gl.Uniform1(_alphaLocation, 0.34f + progress * 0.28f);
                    _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&beamModel);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, _beamVertexCount);

                    _gl.BindVertexArray(_ringVao);
                    var y1 = 0.08f + progress * 1.92f;
                    var y2 = 2.00f - progress * 1.92f;
                    _gl.Uniform1(_alphaLocation, 0.85f);

                    var ring1 = Matrix4x4.CreateScale(1.20f, 1f, 1.20f)
                        * Matrix4x4.CreateTranslation(effectX, y1, effectZ);
                    _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&ring1);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, _ringVertexCount);

                    var ring2 = Matrix4x4.CreateScale(1.42f, 1f, 1.42f)
                        * Matrix4x4.CreateTranslation(effectX, y2, effectZ);
                    _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&ring2);
                    _gl.DrawArrays(PrimitiveType.Triangles, 0, _ringVertexCount);
                }

                _gl.DepthMask(true);
                _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            }

            _gl.Disable(EnableCap.Blend);
            _gl.Uniform1(_alphaLocation, 1f);
        }

        var sceneVisibility = snapshot.IsLevelArrivalActive
            ? snapshot.LevelArrivalProgress
            : snapshot.IsAlienHitPending
                ? 1f - snapshot.AlienHitProgress
                : snapshot.IsLevelTransferActive
                    ? 1f - snapshot.LevelTransferProgress
                    : 1f;
        if (sceneVisibility < 1f)
            DrawSceneFade(sceneVisibility);

        _gl.BindTexture(TextureTarget.Texture2D, 0);
        _gl.BindVertexArray(0);
    }

    private void DrawSceneFade(float visibility)
    {
        var identity = Matrix4x4.Identity;
        _gl.UseProgram(_program);
        _gl.BindVertexArray(_arrivalFadeVao);
        _gl.UniformMatrix4(_modelLocation, 1, false, (float*)&identity);
        _gl.UniformMatrix4(_viewLocation, 1, false, (float*)&identity);
        _gl.UniformMatrix4(_projectionLocation, 1, false, (float*)&identity);
        _gl.Uniform1(_useTextureLocation, 0);
        _gl.Uniform1(_alphaLocation, 1f - Math.Clamp(visibility, 0f, 1f));
        _gl.Uniform3(_tintLocation, 0f, 0f, 0f);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.Blend);
        _gl.Uniform1(_alphaLocation, 1f);
        _gl.Uniform3(_tintLocation, 1f, 1f, 1f);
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

            if (string.Equals(fileName, "blue0.jpg", StringComparison.OrdinalIgnoreCase))
            {
                var grayData = LabyrinthTextureLoader.CreateGrayscaleHighlightCopy(image.Data);
                var grayTexture = _gl.GenTexture();
                _gl.BindTexture(TextureTarget.Texture2D, grayTexture);
                _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
                _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
                _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
                _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
                fixed (byte* grayPixels = grayData)
                    _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, grayPixels);
                _gl.GenerateMipmap(TextureTarget.Texture2D);
                _textures.Add("diamond_gray", grayTexture);
            }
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
uniform float uAlpha;
uniform vec3 uTint;
in vec2 vTexCoord;
in vec3 vColor;
out vec4 FragColor;
void main()
{
    vec4 color = vec4(vColor * uTint, uAlpha);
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
        _gl.DeleteBuffer(_alienVbo);
        _gl.DeleteVertexArray(_alienVao);
        _gl.DeleteBuffer(_alienLeftArmVbo);
        _gl.DeleteVertexArray(_alienLeftArmVao);
        _gl.DeleteBuffer(_alienRightArmVbo);
        _gl.DeleteVertexArray(_alienRightArmVao);
        _gl.DeleteBuffer(_mechanicSpiderVbo);
        _gl.DeleteVertexArray(_mechanicSpiderVao);
        _gl.DeleteBuffer(_mechanicSpiderCableVbo);
        _gl.DeleteVertexArray(_mechanicSpiderCableVao);
        _gl.DeleteBuffer(_beamVbo);
        _gl.DeleteVertexArray(_beamVao);
        _gl.DeleteBuffer(_ringVbo);
        _gl.DeleteVertexArray(_ringVao);
        _gl.DeleteBuffer(_arrivalFadeVbo);
        _gl.DeleteVertexArray(_arrivalFadeVao);
        _gl.DeleteProgram(_program);
    }
}
