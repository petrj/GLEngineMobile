using System.Numerics;

namespace MauiSilkOpenGL;

internal sealed record LabyrinthMeshBatch(string? Texture, int FirstVertex, int VertexCount);

internal sealed record LabyrinthMeshData(float[] Vertices, LabyrinthMeshBatch[] Batches);

internal static class LabyrinthMesh
{
    private const float TileSize = 2.2f;
    private const float WallHeight = 2.8f;
    public const float CeilingHeight = 2.8f;
    public const float MechanicSpiderCableAnchorHeight = 0.17f;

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

        AddExitPortal(builder, snapshot.ExitCell, snapshot.ExitApproach, snapshot.ExitUnlocked);
        return builder.Build();
    }

    public static float[] BuildDiamondVertices()
    {
        var builder = new MeshBuilder();
        AddDiamond(builder, Vector3.Zero);
        return builder.Build().Vertices;
    }

    public static readonly Vector3 AlienLeftShoulder = new(-0.145f, 0.81f, 0.0f);
    public static readonly Vector3 AlienRightShoulder = new(0.145f, 0.81f, 0.0f);

    public static Vector3 GetAlienTint(AlienColor color) => color switch
    {
        AlienColor.Green => new(0.46f, 1.00f, 0.50f),
        AlienColor.Violet => new(0.86f, 0.50f, 1.00f),
        _ => Vector3.One
    };

    public static Vector3 GetDiamondTint(DiamondColor color) => color switch
    {
        DiamondColor.Blue => Vector3.One,
        DiamondColor.Green => new(0.18f, 1.00f, 0.44f),
        DiamondColor.Red => new(1.00f, 0.22f, 0.26f),
        DiamondColor.Gold => new(1.00f, 0.82f, 0.16f),
        DiamondColor.Violet => new(0.76f, 0.34f, 1.00f),
        DiamondColor.Cyan => new(0.16f, 0.96f, 0.96f),
        DiamondColor.Magenta => new(1.00f, 0.28f, 0.76f),
        _ => Vector3.One
    };

    public static float[] BuildAlienBodyVertices()
    {
        var builder = new MeshBuilder();
        AddAlienBody(builder);
        return builder.Build().Vertices;
    }

    public static float[] BuildAlienArmVertices(float side)
    {
        var builder = new MeshBuilder();
        AddAlienArm(builder, side);
        return builder.Build().Vertices;
    }

    public static float[] BuildMechanicSpiderVertices()
    {
        var builder = new MeshBuilder();
        var shell = new Vector3(0.24f, 0.32f, 0.38f);
        var armor = new Vector3(0.43f, 0.53f, 0.57f);
        var darkMetal = new Vector3(0.14f, 0.20f, 0.24f);
        var warningAmber = new Vector3(1.00f, 0.48f, 0.12f);

        AddEllipsoid(builder, new Vector3(0f, -0.02f, -0.09f), 0.25f, 0.14f, 0.31f, 8, 12, shell);
        AddEllipsoid(builder, new Vector3(0f, 0.005f, 0.22f), 0.19f, 0.12f, 0.22f, 8, 12, armor);
        AddBox(builder, -0.14f, 0.112f, -0.12f, 0.14f, 0.16f, 0.17f, darkMetal);
        AddBox(builder, -0.09f, 0.162f, -0.055f, 0.09f, 0.178f, 0.12f, warningAmber);
        AddEllipsoid(builder, new Vector3(-0.075f, 0.035f, 0.405f), 0.035f, 0.027f, 0.018f, 6, 8, warningAmber);
        AddEllipsoid(builder, new Vector3(0.075f, 0.035f, 0.405f), 0.035f, 0.027f, 0.018f, 6, 8, warningAmber);

        foreach (var side in new[] { -1f, 1f })
        {
            for (var index = 0; index < 4; index++)
            {
                var z = (index - 1.5f) * 0.13f;
                var foreAft = index < 2 ? -1f : 1f;
                var root = new Vector3(side * 0.17f, -0.045f, z);
                var knee = new Vector3(side * 0.39f, -0.09f, z + foreAft * 0.10f);
                var foot = new Vector3(side * 0.55f, -0.30f, z + foreAft * 0.20f);

                AddTaperedLimb(builder, root, knee, 0.055f, 0.042f, 6, armor);
                AddEllipsoid(builder, knee, 0.047f, 0.047f, 0.047f, 5, 8, warningAmber);
                AddTaperedLimb(builder, knee, foot, 0.040f, 0.018f, 6, darkMetal);
            }
        }

        return builder.Build().Vertices;
    }

    public static float[] BuildMechanicSpiderCableVertices()
    {
        var builder = new MeshBuilder();
        AddBox(builder, -0.018f, 0f, -0.018f, 0.018f, 1f, 0.018f, new Vector3(0.23f, 0.34f, 0.38f));
        AddBox(builder, -0.032f, 0.89f, -0.032f, 0.032f, 0.92f, 0.032f, new Vector3(0.18f, 0.78f, 0.80f));
        return builder.Build().Vertices;
    }

    public static float[] BuildTeleportBeamVertices()
    {
        var builder = new MeshBuilder();
        const int sides = 16;
        const float radiusBottom = 0.44f;
        const float radiusMid = 0.36f;
        const float radiusTop = 0.50f;
        const float midY = 1.35f;
        const float topY = 2.76f;
        var bottomColor = new Vector3(0.20f, 0.92f, 0.82f);
        var midColor = new Vector3(0.50f, 1.00f, 0.88f);
        var topColor = new Vector3(0.14f, 0.72f, 0.78f);

        for (var i = 0; i < sides; i++)
        {
            var a0 = i * MathF.Tau / sides;
            var a1 = (i + 1) * MathF.Tau / sides;
            var c0 = MathF.Cos(a0);
            var s0 = MathF.Sin(a0);
            var c1 = MathF.Cos(a1);
            var s1 = MathF.Sin(a1);
            var shade = (i & 1) == 0 ? 1.0f : 0.74f;

            var b0 = new Vector3(c0 * radiusBottom, 0.02f, s0 * radiusBottom);
            var b1 = new Vector3(c1 * radiusBottom, 0.02f, s1 * radiusBottom);
            var m0 = new Vector3(c0 * radiusMid, midY, s0 * radiusMid);
            var m1 = new Vector3(c1 * radiusMid, midY, s1 * radiusMid);
            var t0 = new Vector3(c0 * radiusTop, topY, s0 * radiusTop);
            var t1 = new Vector3(c1 * radiusTop, topY, s1 * radiusTop);

            builder.AddQuad(null, b0, b1, m1, m0, (bottomColor + midColor) * (0.5f * shade));
            builder.AddQuad(null, m0, m1, t1, t0, (midColor + topColor) * (0.5f * shade));
        }

        return builder.Build().Vertices;
    }

    public static float[] BuildTeleportRingVertices()
    {
        var builder = new MeshBuilder();
        const int sides = 20;
        const float innerRadius = 0.34f;
        const float outerRadius = 0.56f;
        const float bandHeight = 0.07f;
        var ringColor = new Vector3(0.55f, 1.0f, 0.90f);
        var edgeColor = new Vector3(0.22f, 0.92f, 0.85f);

        for (var i = 0; i < sides; i++)
        {
            var a0 = i * MathF.Tau / sides;
            var a1 = (i + 1) * MathF.Tau / sides;
            var c0 = MathF.Cos(a0);
            var s0 = MathF.Sin(a0);
            var c1 = MathF.Cos(a1);
            var s1 = MathF.Sin(a1);

            // Flat glowing halo disk ring
            var in0 = new Vector3(c0 * innerRadius, 0f, s0 * innerRadius);
            var in1 = new Vector3(c1 * innerRadius, 0f, s1 * innerRadius);
            var out0 = new Vector3(c0 * outerRadius, 0f, s0 * outerRadius);
            var out1 = new Vector3(c1 * outerRadius, 0f, s1 * outerRadius);
            builder.AddQuad(null, in0, in1, out1, out0, ringColor);

            // Thin luminous vertical rim skirt so the ring reads clearly from eye level
            var lo0 = new Vector3(c0 * outerRadius, -bandHeight * 0.5f, s0 * outerRadius);
            var lo1 = new Vector3(c1 * outerRadius, -bandHeight * 0.5f, s1 * outerRadius);
            var hi0 = new Vector3(c0 * outerRadius, bandHeight * 0.5f, s0 * outerRadius);
            var hi1 = new Vector3(c1 * outerRadius, bandHeight * 0.5f, s1 * outerRadius);
            builder.AddQuad(null, lo0, lo1, hi1, hi0, edgeColor);
        }

        return builder.Build().Vertices;
    }

    private static string GetWallTexture((int X, int Z) cell) =>
        $"labWall{Math.Abs(cell.X * 17 + cell.Z * 31) % 30}.jpg";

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

    private static void AddExitPortal(
        MeshBuilder builder,
        (int X, int Z) cell,
        (int X, int Z) approach,
        bool unlocked)
    {
        var approachAlongX = approach.X != 0;
        var depthX = approachAlongX ? -Math.Sign(approach.X) : 0;
        var depthZ = approachAlongX ? 0 : -Math.Sign(approach.Z);
        var centerX = cell.X * TileSize;
        var centerZ = cell.Z * TileSize;
        Vector3 Point(float width, float y, float depth) =>
            new(
                centerX + (approachAlongX ? depth * depthX : width),
                y,
                centerZ + (approachAlongX ? width : depth * depthZ));

        var shellColor = unlocked
            ? new Vector3(0.09f, 0.24f, 0.32f)
            : new Vector3(0.28f, 0.17f, 0.10f);
        var panelColor = unlocked
            ? new Vector3(0.025f, 0.09f, 0.14f)
            : new Vector3(0.12f, 0.065f, 0.035f);
        var glowColor = unlocked
            ? new Vector3(0.22f, 0.96f, 0.92f)
            : new Vector3(0.88f, 0.42f, 0.12f);
        const float topY = 0.085f;

        AddOvalPlatform(builder, Point, 0.88f, 0.72f, 0.015f, topY, shellColor, panelColor);
        AddOvalPlatformRing(builder, Point, 0.94f, 0.76f, 0.86f, 0.68f, topY + 0.005f, glowColor);
        AddOvalPlatformRing(builder, Point, 0.74f, 0.56f, 0.67f, 0.49f, topY + 0.01f, shellColor);
        AddOvalPlatformRing(builder, Point, 0.39f, 0.29f, 0.31f, 0.21f, topY + 0.015f, glowColor);

        for (var side = -1; side <= 1; side += 2)
        {
            builder.AddQuad(null,
                Point(side * 0.53f - 0.035f, topY + 0.012f, -0.10f),
                Point(side * 0.53f + 0.035f, topY + 0.012f, -0.10f),
                Point(side * 0.53f + 0.035f, topY + 0.012f, 0.10f),
                Point(side * 0.53f - 0.035f, topY + 0.012f, 0.10f),
                glowColor);
            builder.AddQuad(null,
                Point(-0.10f, topY + 0.012f, side * 0.43f - 0.025f),
                Point(0.10f, topY + 0.012f, side * 0.43f - 0.025f),
                Point(0.10f, topY + 0.012f, side * 0.43f + 0.025f),
                Point(-0.10f, topY + 0.012f, side * 0.43f + 0.025f),
                glowColor);
        }
    }

    private static void AddOvalPlatform(
        MeshBuilder builder,
        Func<float, float, float, Vector3> point,
        float width,
        float depth,
        float bottomY,
        float topY,
        Vector3 sideColor,
        Vector3 topColor)
    {
        const int segments = 28;
        var center = point(0f, topY, 0f);
        for (var i = 0; i < segments; i++)
        {
            var angle0 = i * MathF.Tau / segments;
            var angle1 = (i + 1) * MathF.Tau / segments;
            var cos0 = MathF.Cos(angle0);
            var sin0 = MathF.Sin(angle0);
            var cos1 = MathF.Cos(angle1);
            var sin1 = MathF.Sin(angle1);
            var top0 = point(width * cos0, topY, depth * sin0);
            var top1 = point(width * cos1, topY, depth * sin1);
            var bottom0 = point(width * cos0, bottomY, depth * sin0);
            var bottom1 = point(width * cos1, bottomY, depth * sin1);

            builder.AddQuad(null, bottom0, bottom1, top1, top0, sideColor);
            builder.AddTriangle(null, center, top0, top1, (i & 1) == 0 ? topColor : topColor * 0.78f);
        }
    }

    private static void AddOvalPlatformRing(
        MeshBuilder builder,
        Func<float, float, float, Vector3> point,
        float outerWidth,
        float outerDepth,
        float innerWidth,
        float innerDepth,
        float y,
        Vector3 color)
    {
        const int segments = 28;
        for (var i = 0; i < segments; i++)
        {
            var angle0 = i * MathF.Tau / segments;
            var angle1 = (i + 1) * MathF.Tau / segments;
            builder.AddQuad(null,
                point(outerWidth * MathF.Cos(angle0), y, outerDepth * MathF.Sin(angle0)),
                point(outerWidth * MathF.Cos(angle1), y, outerDepth * MathF.Sin(angle1)),
                point(innerWidth * MathF.Cos(angle1), y, innerDepth * MathF.Sin(angle1)),
                point(innerWidth * MathF.Cos(angle0), y, innerDepth * MathF.Sin(angle0)),
                color);
        }
    }

    public const float DiamondHeight = 0.88f;

    private static void AddDiamond(MeshBuilder builder, Vector3 center)
    {
        const int sides = 8;
        const float scale = 0.62f;
        const float tableRadius = 0.20f * scale;
        const float girdleRadius = 0.36f * scale;
        const float tableOffsetY = 0.20f * scale;
        const float girdleTopOffsetY = 0.07f * scale;
        const float girdleBottomOffsetY = 0.02f * scale;
        const float culetOffsetY = -0.34f * scale;

        var tableCenter = center + new Vector3(0, tableOffsetY, 0);
        var culet = center + new Vector3(0, culetOffsetY, 0);
        var tableRing = new Vector3[sides];
        var girdleTop = new Vector3[sides];
        var girdleBottom = new Vector3[sides];

        for (var i = 0; i < sides; i++)
        {
            var angle = i * MathF.Tau / sides;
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
            var uvTa = new Vector2(0.50f + MathF.Cos(i * MathF.Tau / sides) * 0.28f,
                0.78f + MathF.Sin(i * MathF.Tau / sides) * 0.10f);
            var uvTb = new Vector2(0.50f + MathF.Cos(next * MathF.Tau / sides) * 0.28f,
                0.78f + MathF.Sin(next * MathF.Tau / sides) * 0.10f);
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
            Math.Clamp(intensity + spec * 0.55f, 0f, 1f),
            Math.Clamp(intensity + spec * 0.55f, 0f, 1f),
            Math.Clamp(intensity + spec * 0.55f, 0f, 1f));

        builder.AddTriangle("blue0.jpg", a, uvA, b, uvB, c, uvC, color);
    }

    private static void AddAlienBody(MeshBuilder builder)
    {
        // Classic small "Gray" alien figure facing +Z, feet resting at y = 0, total height ~1.40 m
        var skinBase = new Vector3(0.76f, 0.80f, 0.84f);
        var skinDark = new Vector3(0.58f, 0.62f, 0.68f);
        var eyeBase = new Vector3(0.03f, 0.04f, 0.06f);
        var glintColor = new Vector3(0.92f, 0.96f, 1.0f);

        // Iconic oversized pear-shaped cranium (wider brow, tapering gently to delicate chin)
        AddAlienHead(builder, new Vector3(0f, 1.15f, 0.02f), 0.185f, 0.225f, 0.205f, 24, 32, skinBase);

        // Large glossy pitch-black tilted almond eyes
        AddAlienEye(builder, new Vector3(-0.088f, 1.105f, 0.165f), -0.34f, -0.32f, 0.068f, 0.095f, 0.042f, eyeBase, glintColor, true);
        AddAlienEye(builder, new Vector3(0.088f, 1.105f, 0.165f), 0.34f, 0.32f, 0.068f, 0.095f, 0.042f, eyeBase, glintColor, false);

        // Slender neck
        AddTaperedLimb(builder, new Vector3(0f, 0.84f, -0.005f), new Vector3(0f, 0.98f, 0.01f), 0.044f, 0.036f, 8, skinDark);

        // Slim tapering torso (pelvis -> waist -> narrow sloping shoulders)
        AddTaperedLimb(builder, new Vector3(0f, 0.50f, 0f), new Vector3(0f, 0.65f, 0.005f), 0.092f, 0.072f, 10, skinBase, 0.72f);
        AddTaperedLimb(builder, new Vector3(0f, 0.64f, 0.005f), new Vector3(0f, 0.84f, 0f), 0.072f, 0.118f, 10, skinBase, 0.66f);
        AddEllipsoid(builder, new Vector3(0f, 0.83f, 0f), 0.155f, 0.055f, 0.085f, 6, 10, skinBase);
        AddEllipsoid(builder, new Vector3(0f, 0.50f, 0f), 0.100f, 0.060f, 0.074f, 6, 10, skinDark);

        // Shoulder joints (animated arms pivot around these exact positions)
        AddEllipsoid(builder, AlienLeftShoulder, 0.042f, 0.042f, 0.042f, 4, 8, skinBase);
        AddEllipsoid(builder, AlienRightShoulder, 0.042f, 0.042f, 0.042f, 4, 8, skinBase);

        // Slim legs and small flat feet grounded at y = 0
        foreach (var side in new[] { -1f, 1f })
        {
            var hip = new Vector3(side * 0.068f, 0.50f, 0f);
            var knee = new Vector3(side * 0.076f, 0.26f, 0.025f);
            var ankle = new Vector3(side * 0.072f, 0.045f, -0.01f);
            AddTaperedLimb(builder, hip, knee, 0.045f, 0.034f, 8, skinDark);
            AddTaperedLimb(builder, knee, ankle, 0.033f, 0.025f, 8, skinBase);
            AddEllipsoid(builder, new Vector3(side * 0.074f, 0.028f, 0.055f), 0.042f, 0.028f, 0.095f, 4, 8, skinDark);
        }
    }

    private static void AddAlienArm(MeshBuilder builder, float side)
    {
        var skinBase = new Vector3(0.76f, 0.80f, 0.84f);
        var skinDark = new Vector3(0.58f, 0.62f, 0.68f);

        // Local coordinates relative to shoulder pivot (0, 0, 0)
        var shoulder = Vector3.Zero;
        var elbow = new Vector3(side * 0.070f, -0.23f, 0.035f);
        var wrist = new Vector3(side * 0.050f, -0.47f, 0.095f);
        var handTip = new Vector3(side * 0.040f, -0.56f, 0.115f);
        AddTaperedLimb(builder, shoulder, elbow, 0.034f, 0.028f, 7, skinBase);
        AddTaperedLimb(builder, elbow, wrist, 0.028f, 0.023f, 7, skinDark);
        AddTaperedLimb(builder, wrist, handTip, 0.030f, 0.016f, 6, skinBase, 0.65f);
    }

    private static readonly Vector3 AlienKeyLight = Vector3.Normalize(new Vector3(0.45f, 0.72f, 0.65f));
    private static readonly Vector3 AlienRimLight = Vector3.Normalize(new Vector3(-0.65f, 0.35f, -0.55f));
    private static readonly Vector3 AlienHalfVector = Vector3.Normalize(AlienKeyLight + new Vector3(0f, 0.1f, 1f));

    private static void AddAlienHead(MeshBuilder builder, Vector3 center, float rx, float ry, float rz, int stacks, int slices, Vector3 baseColor)
    {
        for (var st = 0; st < stacks; st++)
        {
            var phi0 = -MathF.PI / 2f + st * MathF.PI / stacks;
            var phi1 = -MathF.PI / 2f + (st + 1) * MathF.PI / stacks;
            for (var sl = 0; sl < slices; sl++)
            {
                var th0 = sl * MathF.Tau / slices;
                var th1 = (sl + 1) * MathF.Tau / slices;
                var p00 = AlienHeadPoint(center, rx, ry, rz, phi0, th0);
                var p10 = AlienHeadPoint(center, rx, ry, rz, phi0, th1);
                var p11 = AlienHeadPoint(center, rx, ry, rz, phi1, th1);
                var p01 = AlienHeadPoint(center, rx, ry, rz, phi1, th0);
                var c00 = ShadeAlienVertex(AlienHeadNormal(center, rx, ry, rz, phi0, th0, p00), baseColor, 0.18f, 8f);
                var c10 = ShadeAlienVertex(AlienHeadNormal(center, rx, ry, rz, phi0, th1, p10), baseColor, 0.18f, 8f);
                var c11 = ShadeAlienVertex(AlienHeadNormal(center, rx, ry, rz, phi1, th1, p11), baseColor, 0.18f, 8f);
                var c01 = ShadeAlienVertex(AlienHeadNormal(center, rx, ry, rz, phi1, th0, p01), baseColor, 0.18f, 8f);
                AddSmoothAlienQuad(builder, center, p00, c00, p10, c10, p11, c11, p01, c01);
            }
        }
    }

    private static Vector3 AlienHeadNormal(Vector3 center, float rx, float ry, float rz, float phi, float theta, Vector3 point)
    {
        const float eps = 0.005f;
        var dPhi = AlienHeadPoint(center, rx, ry, rz, phi + eps, theta) - AlienHeadPoint(center, rx, ry, rz, phi - eps, theta);
        var dTheta = AlienHeadPoint(center, rx, ry, rz, phi, theta + eps) - AlienHeadPoint(center, rx, ry, rz, phi, theta - eps);
        var normal = Vector3.Cross(dTheta, dPhi);
        if (normal.LengthSquared() < 1e-10f)
            normal = point - center;
        if (normal.LengthSquared() < 1e-10f)
            return Vector3.UnitY;

        normal = Vector3.Normalize(normal);
        if (Vector3.Dot(normal, point - center) < 0f)
            normal = -normal;
        return normal;
    }

    private static Vector3 AlienHeadPoint(Vector3 center, float rx, float ry, float rz, float phi, float theta)
    {
        var sinP = MathF.Sin(phi);
        var cosP = MathF.Cos(phi);
        // Wider dome at the top, tapering sharply into a narrow alien chin at the bottom
        var pear = sinP >= 0f ? 1.0f + sinP * 0.22f : 1.0f + sinP * 0.44f;
        var chinForward = sinP < -0.1f ? (-sinP - 0.1f) * 0.045f * MathF.Max(0f, MathF.Cos(theta)) : 0f;
        return center + new Vector3(
            cosP * MathF.Sin(theta) * rx * pear,
            sinP * ry,
            cosP * MathF.Cos(theta) * rz * pear + chinForward);
    }

    private static void AddAlienEye(
        MeshBuilder builder, Vector3 center, float rollZ, float yawY,
        float rx, float ry, float rz, Vector3 eyeColor, Vector3 glintColor, bool isLeft)
    {
        var rot = Matrix4x4.CreateRotationZ(rollZ) * Matrix4x4.CreateRotationY(yawY);
        const int stacks = 12;
        const int slices = 16;
        for (var st = 0; st < stacks; st++)
        {
            var phi0 = -MathF.PI / 2f + st * MathF.PI / stacks;
            var phi1 = -MathF.PI / 2f + (st + 1) * MathF.PI / stacks;
            for (var sl = 0; sl < slices; sl++)
            {
                var th0 = sl * MathF.Tau / slices;
                var th1 = (sl + 1) * MathF.Tau / slices;
                var l00 = SpherePt(rx, ry, rz, phi0, th0);
                var l10 = SpherePt(rx, ry, rz, phi0, th1);
                var l11 = SpherePt(rx, ry, rz, phi1, th1);
                var l01 = SpherePt(rx, ry, rz, phi1, th0);
                var p00 = center + Vector3.Transform(l00, rot);
                var p10 = center + Vector3.Transform(l10, rot);
                var p11 = center + Vector3.Transform(l11, rot);
                var p01 = center + Vector3.Transform(l01, rot);
                var c00 = ShadeAlienVertex(EllipsoidNormal(l00, rx, ry, rz, rot), eyeColor, 0.55f, 20f);
                var c10 = ShadeAlienVertex(EllipsoidNormal(l10, rx, ry, rz, rot), eyeColor, 0.55f, 20f);
                var c11 = ShadeAlienVertex(EllipsoidNormal(l11, rx, ry, rz, rot), eyeColor, 0.55f, 20f);
                var c01 = ShadeAlienVertex(EllipsoidNormal(l01, rx, ry, rz, rot), eyeColor, 0.55f, 20f);
                AddSmoothAlienQuad(builder, center, p00, c00, p10, c10, p11, c11, p01, c01);
            }
        }

        // Tiny bright wet glint dot on the upper outer edge of each black eye
        var glintCenter = center + new Vector3(isLeft ? 0.014f : -0.014f, 0.028f, rz * 0.92f);
        AddEllipsoidFlat(builder, glintCenter, 0.012f, 0.014f, 0.008f, glintColor);
    }

    private static void AddEllipsoid(MeshBuilder builder, Vector3 center, float rx, float ry, float rz, int stacks, int slices, Vector3 baseColor)
    {
        for (var st = 0; st < stacks; st++)
        {
            var phi0 = -MathF.PI / 2f + st * MathF.PI / stacks;
            var phi1 = -MathF.PI / 2f + (st + 1) * MathF.PI / stacks;
            for (var sl = 0; sl < slices; sl++)
            {
                var th0 = sl * MathF.Tau / slices;
                var th1 = (sl + 1) * MathF.Tau / slices;
                var p00 = center + SpherePt(rx, ry, rz, phi0, th0);
                var p10 = center + SpherePt(rx, ry, rz, phi0, th1);
                var p11 = center + SpherePt(rx, ry, rz, phi1, th1);
                var p01 = center + SpherePt(rx, ry, rz, phi1, th0);
                AddAlienQuad(builder, center, p00, p10, p11, p01, baseColor, 0.14f, 8f);
            }
        }
    }

    private static void AddEllipsoidFlat(MeshBuilder builder, Vector3 center, float rx, float ry, float rz, Vector3 color)
    {
        const int stacks = 6;
        const int slices = 10;
        for (var st = 0; st < stacks; st++)
        {
            var phi0 = -MathF.PI / 2f + st * MathF.PI / stacks;
            var phi1 = -MathF.PI / 2f + (st + 1) * MathF.PI / stacks;
            for (var sl = 0; sl < slices; sl++)
            {
                var th0 = sl * MathF.Tau / slices;
                var th1 = (sl + 1) * MathF.Tau / slices;
                var p00 = center + SpherePt(rx, ry, rz, phi0, th0);
                var p10 = center + SpherePt(rx, ry, rz, phi0, th1);
                var p11 = center + SpherePt(rx, ry, rz, phi1, th1);
                var p01 = center + SpherePt(rx, ry, rz, phi1, th0);
                builder.AddQuad(null, p00, p10, p11, p01, color);
            }
        }
    }

    private static Vector3 SpherePt(float rx, float ry, float rz, float phi, float theta) => new(
        MathF.Cos(phi) * MathF.Sin(theta) * rx,
        MathF.Sin(phi) * ry,
        MathF.Cos(phi) * MathF.Cos(theta) * rz);

    private static void AddTaperedLimb(MeshBuilder builder, Vector3 start, Vector3 end, float r0, float r1, int sides, Vector3 baseColor, float zScale = 1f)
    {
        var axis = end - start;
        if (axis.LengthSquared() < 1e-8f)
            return;

        var up = Vector3.Normalize(axis);
        var refVec = MathF.Abs(Vector3.Dot(up, Vector3.UnitZ)) > 0.9f ? Vector3.UnitX : Vector3.UnitZ;
        var right = Vector3.Normalize(Vector3.Cross(refVec, up));
        var forward = Vector3.Normalize(Vector3.Cross(up, right));
        var center = (start + end) * 0.5f;

        for (var i = 0; i < sides; i++)
        {
            var a0 = i * MathF.Tau / sides;
            var a1 = (i + 1) * MathF.Tau / sides;
            var d0 = right * MathF.Cos(a0) + forward * (MathF.Sin(a0) * zScale);
            var d1 = right * MathF.Cos(a1) + forward * (MathF.Sin(a1) * zScale);
            var p00 = start + d0 * r0;
            var p10 = start + d1 * r0;
            var p11 = end + d1 * r1;
            var p01 = end + d0 * r1;
            AddAlienQuad(builder, center, p00, p10, p11, p01, baseColor, 0.14f, 8f);
        }
    }

    private static Vector3 EllipsoidNormal(Vector3 localPoint, float rx, float ry, float rz, Matrix4x4 rotation)
    {
        var n = new Vector3(localPoint.X / (rx * rx), localPoint.Y / (ry * ry), localPoint.Z / (rz * rz));
        if (n.LengthSquared() < 1e-10f)
            return Vector3.UnitZ;
        return Vector3.Normalize(Vector3.TransformNormal(n, rotation));
    }

    private static Vector3 ShadeAlienVertex(Vector3 normal, Vector3 baseColor, float specStrength, float specPower)
    {
        var key = MathF.Max(Vector3.Dot(normal, AlienKeyLight), 0f);
        var rim = MathF.Max(Vector3.Dot(normal, AlienRimLight), 0f);
        var spec = MathF.Pow(MathF.Max(Vector3.Dot(normal, AlienHalfVector), 0f), specPower);
        var shade = 0.44f + 0.48f * key;
        return new Vector3(
            Math.Clamp(baseColor.X * shade + rim * 0.18f + spec * specStrength, 0f, 1f),
            Math.Clamp(baseColor.Y * shade + rim * 0.24f + spec * specStrength, 0f, 1f),
            Math.Clamp(baseColor.Z * shade + rim * 0.28f + spec * specStrength, 0f, 1f));
    }

    private static void AddSmoothAlienQuad(
        MeshBuilder builder, Vector3 partCenter,
        Vector3 a, Vector3 cA,
        Vector3 b, Vector3 cB,
        Vector3 c, Vector3 cC,
        Vector3 d, Vector3 cD)
    {
        AddSmoothAlienTriangle(builder, partCenter, a, cA, b, cB, c, cC);
        AddSmoothAlienTriangle(builder, partCenter, a, cA, c, cC, d, cD);
    }

    private static void AddSmoothAlienTriangle(
        MeshBuilder builder, Vector3 partCenter,
        Vector3 a, Vector3 cA,
        Vector3 b, Vector3 cB,
        Vector3 c, Vector3 cC)
    {
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.LengthSquared() < 1e-10f)
            return;

        var faceCenter = (a + b + c) / 3f;
        if (Vector3.Dot(normal, faceCenter - partCenter) < 0f)
        {
            (b, c) = (c, b);
            (cB, cC) = (cC, cB);
        }

        builder.AddColoredTriangle(null, a, cA, b, cB, c, cC);
    }

    private static void AddAlienQuad(
        MeshBuilder builder, Vector3 partCenter,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 baseColor, float specStrength, float specPower)
    {
        AddAlienFacet(builder, partCenter, a, b, c, baseColor, specStrength, specPower);
        AddAlienFacet(builder, partCenter, a, c, d, baseColor, specStrength, specPower);
    }

    private static void AddAlienFacet(
        MeshBuilder builder, Vector3 partCenter,
        Vector3 a, Vector3 b, Vector3 c,
        Vector3 baseColor, float specStrength, float specPower)
    {
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.LengthSquared() < 1e-8f)
            return;

        normal = Vector3.Normalize(normal);
        var faceCenter = (a + b + c) / 3f;
        if (Vector3.Dot(normal, faceCenter - partCenter) < 0f)
        {
            (b, c) = (c, b);
            normal = -normal;
        }

        var key = MathF.Max(Vector3.Dot(normal, AlienKeyLight), 0f);
        var rim = MathF.Max(Vector3.Dot(normal, AlienRimLight), 0f);
        var spec = MathF.Pow(MathF.Max(Vector3.Dot(normal, AlienHalfVector), 0f), specPower);
        var shade = 0.44f + 0.48f * key;
        var color = new Vector3(
            Math.Clamp(baseColor.X * shade + rim * 0.18f + spec * specStrength, 0f, 1f),
            Math.Clamp(baseColor.Y * shade + rim * 0.24f + spec * specStrength, 0f, 1f),
            Math.Clamp(baseColor.Z * shade + rim * 0.28f + spec * specStrength, 0f, 1f));

        builder.AddTriangle(null, a, Vector2.Zero, b, Vector2.Zero, c, Vector2.Zero, color);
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

        public void AddColoredTriangle(string? texture, Vector3 a, Vector3 cA, Vector3 b, Vector3 cB, Vector3 c, Vector3 cC)
        {
            AddVertex(texture, a, Vector2.Zero, cA);
            AddVertex(texture, b, Vector2.Zero, cB);
            AddVertex(texture, c, Vector2.Zero, cC);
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
