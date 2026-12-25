using Microsoft.Maui.Storage;

namespace MauiSilkOpenGL;

internal static class GameProgressStore
{
    private const string SavedLevelPreference = "SavedLabyrinthLevel";

    public static int SavedLevel => Math.Max(1, Preferences.Get(SavedLevelPreference, 1));

    public static void SaveLevel(int level) =>
        Preferences.Set(SavedLevelPreference, Math.Max(1, level));
}
