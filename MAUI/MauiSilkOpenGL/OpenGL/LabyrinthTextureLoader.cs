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
        "labWallF.jpg",
        "labWallL.jpg",
        "labWallS.jpg"
    ];

    public static ImageResult Load(string packagePath)
    {
        using var stream = FileSystem.OpenAppPackageFileAsync(packagePath).GetAwaiter().GetResult();
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        FlipVertically(image.Data, image.Width, image.Height);
        return image;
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
