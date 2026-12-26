#if ANDROID
namespace MauiSilkOpenGL;

internal static class AndroidStartupLog
{
    private const string Tag = "Easy3DLabyrinth.Startup";

    public static void Info(string message) => global::Android.Util.Log.Info(Tag, message);
}
#endif
