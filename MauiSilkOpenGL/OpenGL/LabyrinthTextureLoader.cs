using StbImageSharp;

namespace MauiSilkOpenGL.OpenGL;

internal static class LabyrinthTextureLoader
{
    public static readonly string[] TextureFiles =
    [
        "blue0.jpg",
        "labBottom.png",
        "labBottomF.jpg",
        "labBottomL.jpg",
        "labBottomS.jpg",
        "labTop.jpg",
        "labTopF.jpg",
        "labTopL.jpg",
        "labTopS.jpg",
        "labWall0.jpg",
        "labWall1.jpg",
        "labWall2.jpg",
        "labWall3.jpg",
        "labWall4.jpg",
        "labWall5.jpg",
        "labWall6.jpg",
        "labWall7.jpg",
        "labWall8.jpg",
        "labWall9.jpg",
        "labWall10.jpg",
        "labWall11.jpg",
        "labWall12.jpg",
        "labWall13.jpg",
        "labWall14.jpg",
        "labWall15.jpg",
        "labWall16.jpg",
        "labWall17.jpg",
        "labWall18.jpg",
        "labWall19.jpg",
        "labWall20.jpg",
        "labWall21.jpg",
        "labWall22.jpg",
        "labWall23.jpg",
        "labWall24.jpg",
        "labWall25.jpg",
        "labWall26.jpg",
        "labWall27.jpg",
        "labWall28.jpg",
        "labWall29.jpg",
        "labWallF.jpg",
        "labWallL.jpg",
        "labWallS.jpg"
    ];

    public static ImageResult Load(string packagePath)
    {
        using var stream = FileSystem.OpenAppPackageFileAsync(packagePath).GetAwaiter().GetResult();
        var image = LoadImage(stream);
        FlipVertically(image.Data, image.Width, image.Height);
        return image;
    }

    internal static ImageResult LoadImage(Stream stream)
    {
        // Android's AssetManager stream (InputStreamInvoker) is non-seekable,
        // while StbImageSharp calls Seek() while probing image formats.
        if (stream.CanSeek)
            return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        memory.Position = 0;
        return ImageResult.FromStream(memory, ColorComponents.RedGreenBlueAlpha);
    }

    internal static byte[] CreateGrayscaleHighlightCopy(byte[] rgba)
    {
        var result = new byte[rgba.Length];
        var minL = 255f;
        var maxL = 0f;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var l = 0.299f * rgba[i] + 0.587f * rgba[i + 1] + 0.114f * rgba[i + 2];
            if (l < minL) minL = l;
            if (l > maxL) maxL = l;
        }

        var range = MathF.Max(maxL - minL, 1f);
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var l = 0.299f * rgba[i] + 0.587f * rgba[i + 1] + 0.114f * rgba[i + 2];
            var normalized = (l - minL) / range;
            var bright = (byte)Math.Clamp((0.40f + 0.60f * normalized) * 255f, 0f, 255f);
            result[i] = bright;
            result[i + 1] = bright;
            result[i + 2] = bright;
            result[i + 3] = rgba[i + 3];
        }

        return result;
    }

    private static void FlipVertically(byte[] pixels, int width, int height)
    {
        var rowLength = width * 4;
        var row = new byte[rowLength];
        for (var y = 0; y < height / 2; y++)
        {
            var oppositeY = height - y - 1;
            Buffer.BlockCopy(pixels, y * rowLength, row, 0, rowLength);
            Buffer.BlockCopy(pixels, oppositeY * rowLength, pixels, y * rowLength, rowLength);
            Buffer.BlockCopy(row, 0, pixels, oppositeY * rowLength, rowLength);
        }
    }
}
