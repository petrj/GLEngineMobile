using System.Globalization;
using System.Numerics;

namespace MauiSilkOpenGL.OpenGL;

internal sealed record SpaceDemoMeshBatch(string? Texture, int FirstVertex, int VertexCount);

internal sealed class SpaceDemoEnterpriseMesh
{
    private const float TargetLength = 3.6f;
    private static readonly Vector3 VertexColor = new(0.82f, 0.86f, 0.92f);
    private readonly EnterpriseVertex[] _vertices;

    private SpaceDemoEnterpriseMesh(EnterpriseVertex[] vertices)
    {
        _vertices = vertices;
    }

    public static SpaceDemoEnterpriseMesh Load()
    {
        using var stream = FileSystem.OpenAppPackageFileAsync("SpaceTextures/enterprise.mesh").GetAwaiter().GetResult();
        using var reader = new StreamReader(stream);
        var positions = new List<Vector3>();
        var textureCoordinates = new List<Vector2>();
        var rawVertices = new List<EnterpriseVertex>();
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0 || tokens[0].StartsWith('#'))
                continue;

            if (tokens[0] == "v" && tokens.Length >= 4)
            {
                positions.Add(new Vector3(
                    ParseFloat(tokens[1]),
                    ParseFloat(tokens[2]),
                    ParseFloat(tokens[3])));
            }
            else if (tokens[0] == "vt" && tokens.Length >= 3)
            {
                textureCoordinates.Add(new Vector2(ParseFloat(tokens[1]), ParseFloat(tokens[2])));
            }
            else if (tokens[0] == "f" && tokens.Length >= 4)
            {
                var face = tokens.Skip(1).Select(token => ParseVertex(token, positions, textureCoordinates)).ToArray();
                for (var i = 1; i < face.Length - 1; i++)
                {
                    if (Vector3.Cross(face[i].Position - face[0].Position, face[i + 1].Position - face[0].Position).LengthSquared() < 0.000001f)
                        continue;

                    rawVertices.Add(face[0]);
                    rawVertices.Add(face[i]);
                    rawVertices.Add(face[i + 1]);
                }
            }
        }

        if (rawVertices.Count == 0)
            throw new InvalidDataException("Enterprise mesh data contains no renderable triangles.");

        foreach (var vertex in rawVertices)
        {
            min = Vector3.Min(min, vertex.Position);
            max = Vector3.Max(max, vertex.Position);
        }

        var maxExtent = MathF.Max(max.X - min.X, MathF.Max(max.Y - min.Y, max.Z - min.Z));
        if (maxExtent <= 0f)
            throw new InvalidDataException("Enterprise mesh data has no measurable size.");

        var scale = TargetLength / maxExtent;
        var center = (min + max) * 0.5f;
        var vertices = rawVertices
            .Select(vertex => new EnterpriseVertex((vertex.Position - center) * scale, vertex.TextureCoordinate))
            .ToArray();
        return new SpaceDemoEnterpriseMesh(vertices);
    }

    public void AddTo(List<float> vertices, Vector3 center, float yaw)
    {
        var cosine = MathF.Cos(yaw);
        var sine = MathF.Sin(yaw);

        foreach (var vertex in _vertices)
        {
            var position = vertex.Position;
            vertices.Add(center.X + position.X * cosine + position.Z * sine);
            vertices.Add(center.Y + position.Y);
            vertices.Add(center.Z - position.X * sine + position.Z * cosine);
            vertices.Add(vertex.TextureCoordinate.X);
            vertices.Add(vertex.TextureCoordinate.Y);
            vertices.Add(VertexColor.X);
            vertices.Add(VertexColor.Y);
            vertices.Add(VertexColor.Z);
        }
    }

    private static EnterpriseVertex ParseVertex(string token, IReadOnlyList<Vector3> positions, IReadOnlyList<Vector2> textureCoordinates)
    {
        var indices = token.Split('/');
        if (indices.Length < 2)
            throw new InvalidDataException($"Enterprise mesh face vertex '{token}' has no texture coordinate.");

        var positionIndex = int.Parse(indices[0], NumberStyles.Integer, CultureInfo.InvariantCulture) - 1;
        var textureIndex = int.Parse(indices[1], NumberStyles.Integer, CultureInfo.InvariantCulture) - 1;
        if ((uint)positionIndex >= (uint)positions.Count || (uint)textureIndex >= (uint)textureCoordinates.Count)
            throw new InvalidDataException($"Enterprise mesh face vertex '{token}' references a missing vertex or texture coordinate.");
        return new EnterpriseVertex(positions[positionIndex], textureCoordinates[textureIndex]);
    }

    private static float ParseFloat(string value) =>
        float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private readonly record struct EnterpriseVertex(Vector3 Position, Vector2 TextureCoordinate);
}
