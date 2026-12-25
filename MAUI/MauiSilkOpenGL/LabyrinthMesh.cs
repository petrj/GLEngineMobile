using System.Numerics;

namespace MauiSilkOpenGL;

internal sealed record LabyrinthMeshBatch(string? Texture, int FirstVertex, int VertexCount);

internal sealed record LabyrinthMeshData(float[] Vertices, LabyrinthMeshBatch[] Batches);

internal static class LabyrinthMesh
{
    private const float TileSize = 2.2f;
    private const float WallHeight = 2.8f;
    private const float CeilingHeight = 2.8f;

    public static LabyrinthMeshData Build(LabyrinthSnapshot snapshot)
    {
        var builder = new MeshBuilder();
        var openCells = snapshot.OpenCells.ToHashSet();
        var startCell = snapshot.StartCell;

        foreach (var cell in snapshot.OpenCells)
        {
            var x = cell.X * TileSize;
            var z = cell.Z * TileSize;
            var x0 = x - TileSize / 2;
            var x1 = x + TileSize / 2;
            var z0 = z - TileSize / 2;
            var z1 = z + TileSize / 2;
            var isStart = cell == startCell;
            var isExit = cell == snapshot.ExitCell;
            var suffix = isStart ? "S" : isExit ? snapshot.ExitUnlocked ? "F" : "L" : string.Empty;
            var floorTexture = isStart || isExit ? $"labBottom{suffix}.jpg" : "labBottom.png";
            var ceilingTexture = isStart || isExit ? $"labTop{suffix}.jpg" : "labTop.jpg";

            builder.AddQuad(floorTexture, new(x0, 0, z0), new(x1, 0, z0), new(x1, 0, z1), new(x0, 0, z1), Vector3.One);
            builder.AddQuad(ceilingTexture, new(x0, CeilingHeight, z1), new(x1, CeilingHeight, z1), new(x1, CeilingHeight, z0), new(x0, CeilingHeight, z0), Vector3.One);

            var wall = new Vector3(1f, 1f, 1f);
            var wallTexture = isStart || isExit ? $"labWall{suffix}.jpg" : GetWallTexture(cell);
            if (!IsOpen(openCells, cell.X, cell.Z - 1))
                AddWall(builder, wallTexture, x0, x1, z0, true, wall);
            if (!IsOpen(openCells, cell.X, cell.Z + 1))
                AddWall(builder, wallTexture, x0, x1, z1, true, wall);
            if (!IsOpen(openCells, cell.X - 1, cell.Z))
                AddWall(builder, wallTexture, z0, z1, x0, false, wall);
            if (!IsOpen(openCells, cell.X + 1, cell.Z))
                AddWall(builder, wallTexture, z0, z1, x1, false, wall);
        }

        AddExitFrame(builder, snapshot.ExitCell, snapshot.ExitApproach.X != 0, snapshot.ExitUnlocked);
        foreach (var cell in snapshot.Diamonds)
            AddDiamond(builder, cell);
        return builder.Build();
    }

    private static string GetWallTexture((int X, int Z) cell) =>
        $"labWall{Math.Abs(cell.X * 17 + cell.Z * 31) % 4}.jpg";

    private static bool IsOpen(HashSet<(int X, int Z)> openCells, int x, int z) =>
        openCells.Contains((x, z));

    private static void AddWall(MeshBuilder builder, string texture, float start, float end, float edge, bool alongX, Vector3 color)
    {
        var a = alongX ? new Vector3(start, 0, edge) : new Vector3(edge, 0, start);
        var b = alongX ? new Vector3(end, 0, edge) : new Vector3(edge, 0, end);
        var c = alongX ? new Vector3(end, WallHeight, edge) : new Vector3(edge, WallHeight, end);
        var d = alongX ? new Vector3(start, WallHeight, edge) : new Vector3(edge, WallHeight, start);
        builder.AddQuad(texture, a, b, c, d, color);
    }

    private static void AddExitFrame(MeshBuilder builder, (int X, int Z) cell, bool approachAlongX, bool unlocked)
    {
        var color = unlocked ? new Vector3(0.1f, 0.9f, 0.35f) : new Vector3(0.95f, 0.45f, 0.08f);
        var centerX = cell.X * TileSize;
        var centerZ = cell.Z * TileSize;
        if (approachAlongX)
        {
            AddBox(builder, centerX - 0.22f, 0, centerZ - 0.78f, centerX + 0.22f, 2.35f, centerZ - 0.53f, color);
            AddBox(builder, centerX - 0.22f, 0, centerZ + 0.53f, centerX + 0.22f, 2.35f, centerZ + 0.78f, color);
            AddBox(builder, centerX - 0.22f, 2.1f, centerZ - 0.78f, centerX + 0.22f, 2.35f, centerZ + 0.78f, color);
            return;
        }

        AddBox(builder, centerX - 0.78f, 0, centerZ - 0.22f, centerX - 0.53f, 2.35f, centerZ + 0.22f, color);
        AddBox(builder, centerX + 0.53f, 0, centerZ - 0.22f, centerX + 0.78f, 2.35f, centerZ + 0.22f, color);
        AddBox(builder, centerX - 0.78f, 2.1f, centerZ - 0.22f, centerX + 0.78f, 2.35f, centerZ + 0.22f, color);
    }

    private static void AddDiamond(MeshBuilder builder, (int X, int Z) cell)
    {
        const int sides = 8;
        const float tableRadius = 0.20f;
        const float girdleRadius = 0.36f;
        const float tableOffsetY = 0.20f;
        const float girdleTopOffsetY = 0.07f;
        const float girdleBottomOffsetY = 0.02f;
        const float culetOffsetY = -0.34f;

        var center = new Vector3(cell.X * TileSize, 0.88f, cell.Z * TileSize);
        var angleOffset = ((cell.X * 37 + cell.Z * 53) & 7) * (MathF.PI / 16f);

        var tableCenter = center + new Vector3(0, tableOffsetY, 0);
        var culet = center + new Vector3(0, culetOffsetY, 0);
        var tableRing = new Vector3[sides];
        var girdleTop = new Vector3[sides];
        var girdleBottom = new Vector3[sides];

        for (var i = 0; i < sides; i++)
        {
            var angle = angleOffset + (i * MathF.Tau / sides);
            var cos = MathF.Cos(angle);
            var sin = MathF.Sin(angle);
            tableRing[i] = center + new Vector3(cos * tableRadius, tableOffsetY, sin * tableRadius);
            girdleTop[i] = center + new Vector3(cos * girdleRadius, girdleTopOffsetY, sin * girdleRadius);
            girdleBottom[i] = center + new Vector3(cos * girdleRadius, girdleBottomOffsetY, sin * girdleRadius);
        }

        // Classic brilliant-cut gem: flat octagonal table, beveled crown, thin girdle, deep tapered pavilion
        var tableUvCenter = new Vector2(0.50f, 0.86f);
        for (var i = 0; i < sides; i++)
        {
            var next = (i + 1) % sides;
            var u0 = 0.16f + (i / (float)sides) * 0.68f;
            var u1 = 0.16f + ((i + 1) / (float)sides) * 0.68f;
            var facetContrast = (i & 1) == 0 ? 1.0f : 0.78f;

            // Flat top table facet
            var uvTa = new Vector2(0.50f + MathF.Cos(angleOffset + i * MathF.Tau / sides) * 0.28f,
                0.78f + MathF.Sin(angleOffset + i * MathF.Tau / sides) * 0.10f);
            var uvTb = new Vector2(0.50f + MathF.Cos(angleOffset + next * MathF.Tau / sides) * 0.28f,
                0.78f + MathF.Sin(angleOffset + next * MathF.Tau / sides) * 0.10f);
            AddDiamondFacet(builder, center, tableCenter, tableRing[i], tableRing[next],
                tableUvCenter, uvTa, uvTb, 0.96f + (i & 1) * 0.04f);

            // Beveled crown (split into two triangles per trapezoidal facet)
            AddDiamondFacet(builder, center, tableRing[i], girdleTop[i], girdleTop[next],
                new Vector2(u0, 0.84f), new Vector2(u0, 0.56f), new Vector2(u1, 0.56f), facetContrast);
            AddDiamondFacet(builder, center, tableRing[i], girdleTop[next], tableRing[next],
                new Vector2(u0, 0.84f), new Vector2(u1, 0.56f), new Vector2(u1, 0.84f), facetContrast * 1.06f);

            // Narrow girdle band
            AddDiamondFacet(builder, center, girdleTop[i], girdleBottom[i], girdleBottom[next],
                new Vector2(u0, 0.56f), new Vector2(u0, 0.46f), new Vector2(u1, 0.46f), facetContrast * 0.92f);
            AddDiamondFacet(builder, center, girdleTop[i], girdleBottom[next], girdleTop[next],
                new Vector2(u0, 0.56f), new Vector2(u1, 0.46f), new Vector2(u1, 0.56f), facetContrast * 0.92f);

            // Deep tapered pavilion down to the culet point
            AddDiamondFacet(builder, center, girdleBottom[i], culet, girdleBottom[next],
                new Vector2(u0, 0.48f), new Vector2(0.50f, 0.10f), new Vector2(u1, 0.48f), facetContrast);
        }
    }

    private static readonly Vector3 DiamondKeyLight = Vector3.Normalize(new Vector3(0.45f, 0.82f, 0.35f));
    private static readonly Vector3 DiamondRimLight = Vector3.Normalize(new Vector3(-0.60f, 0.25f, -0.55f));
    private static readonly Vector3 DiamondHalfVector = Vector3.Normalize(DiamondKeyLight + new Vector3(0f, 0.2f, 1f));

    private static void AddDiamondFacet(
        MeshBuilder builder,
        Vector3 diamondCenter,
        Vector3 a, Vector3 b, Vector3 c,
        Vector2 uvA, Vector2 uvB, Vector2 uvC,
        float facetContrast)
    {
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.LengthSquared() < 1e-8f)
            return;

        normal = Vector3.Normalize(normal);
        var faceCenter = (a + b + c) / 3f;
        if (Vector3.Dot(normal, faceCenter - diamondCenter) < 0f)
        {
            (b, c) = (c, b);
            (uvB, uvC) = (uvC, uvB);
            normal = -normal;
        }

        // Per-facet directional + rim + sparkle shading so every edge reads crisply in 3D without shader changes
        var key = MathF.Max(Vector3.Dot(normal, DiamondKeyLight), 0f);
        var rim = MathF.Max(Vector3.Dot(normal, DiamondRimLight), 0f);
        var spec = MathF.Pow(MathF.Max(Vector3.Dot(normal, DiamondHalfVector), 0f), 14f);
        var intensity = Math.Clamp((0.36f + 0.56f * key + 0.26f * rim) * facetContrast, 0.30f, 1.0f);
        var color = new Vector3(
            Math.Clamp(intensity * 0.82f + spec * 0.55f, 0f, 1f),
            Math.Clamp(intensity * 0.94f + spec * 0.55f, 0f, 1f),
            Math.Clamp(intensity * 1.08f + spec * 0.55f, 0f, 1f));

        builder.AddTriangle("blue0.jpg", a, uvA, b, uvB, c, uvC, color);
    }

    private static void AddBox(MeshBuilder builder, float x0, float y0, float z0, float x1, float y1, float z1, Vector3 color)
    {
        var p000 = new Vector3(x0, y0, z0);
        var p001 = new Vector3(x0, y0, z1);
        var p010 = new Vector3(x0, y1, z0);
        var p011 = new Vector3(x0, y1, z1);
        var p100 = new Vector3(x1, y0, z0);
        var p101 = new Vector3(x1, y0, z1);
        var p110 = new Vector3(x1, y1, z0);
        var p111 = new Vector3(x1, y1, z1);
        builder.AddQuad(null, p000, p100, p110, p010, color);
        builder.AddQuad(null, p101, p001, p011, p111, color);
        builder.AddQuad(null, p001, p000, p010, p011, color);
        builder.AddQuad(null, p100, p101, p111, p110, color);
        builder.AddQuad(null, p010, p110, p111, p011, color);
        builder.AddQuad(null, p001, p101, p100, p000, color);
    }

    private sealed class MeshBuilder
    {
        private readonly Dictionary<string, List<float>> _vertices = new();
        private readonly List<string> _materialOrder = new();

        public void AddQuad(string? texture, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color)
        {
            AddTriangle(texture, a, new Vector2(0, 0), b, new Vector2(1, 0), c, new Vector2(1, 1), color);
            AddTriangle(texture, a, new Vector2(0, 0), c, new Vector2(1, 1), d, new Vector2(0, 1), color);
        }

        public void AddTriangle(string? texture, Vector3 a, Vector3 b, Vector3 c, Vector3 color)
        {
            AddTriangle(texture, a, new Vector2(0.5f, 1), b, new Vector2(0, 0), c, new Vector2(1, 0), color);
        }

        public void AddTriangle(string? texture, Vector3 a, Vector2 uvA, Vector3 b, Vector2 uvB, Vector3 c, Vector2 uvC, Vector3 color)
        {
            AddVertex(texture, a, uvA, color);
            AddVertex(texture, b, uvB, color);
            AddVertex(texture, c, uvC, color);
        }

        public LabyrinthMeshData Build()
        {
            var totalLength = _materialOrder.Sum(texture => _vertices[texture].Count);
            var vertices = new float[totalLength];
            var batches = new LabyrinthMeshBatch[_materialOrder.Count];
            var offset = 0;
            for (var i = 0; i < _materialOrder.Count; i++)
            {
                var texture = _materialOrder[i];
                var materialVertices = _vertices[texture];
                var vertexCount = materialVertices.Count / 8;
                materialVertices.CopyTo(vertices, offset);
                batches[i] = new LabyrinthMeshBatch(texture.Length == 0 ? null : texture, offset / 8, vertexCount);
                offset += materialVertices.Count;
            }
            return new LabyrinthMeshData(vertices, batches);
        }

        private void AddVertex(string? texture, Vector3 position, Vector2 uv, Vector3 color)
        {
            var key = texture ?? string.Empty;
            if (!_vertices.TryGetValue(key, out var vertices))
            {
                vertices = new List<float>();
                _vertices.Add(key, vertices);
                _materialOrder.Add(key);
            }
            vertices.Add(position.X);
            vertices.Add(position.Y);
            vertices.Add(position.Z);
            vertices.Add(uv.X);
            vertices.Add(uv.Y);
            vertices.Add(color.X);
            vertices.Add(color.Y);
            vertices.Add(color.Z);
        }
    }
}
