using System.Globalization;
using System.Reflection;
using System.Resources;

namespace MauiSilkOpenGL;

public sealed record LanguageOption(string CultureName, string NativeName);

public static class LocalizationManager
{
    public const string LanguagePreference = "AppLanguage";

    private static readonly ResourceManager Resources = new(
        "MauiSilkOpenGL.Resources.Strings.AppResources",
        typeof(App).Assembly);

    public static LanguageOption[] SupportedLanguages { get; } =
    [
        new("en-US", "English"),
        new("ar-SA", "العربية"),
        new("az-Latn-AZ", "Azərbaycanca"),
        new("bn-BD", "বাংলা"),
        new("cs-CZ", "Čeština"),
        new("fr-FR", "Français"),
        new("de-DE", "Deutsch"),
        new("el-GR", "Ελληνικά"),
        new("hi-IN", "हिन्दी"),
        new("id-ID", "Bahasa Indonesia"),
        new("it-IT", "Italiano"),
        new("ja-JP", "日本語"),
        new("zh-CN", "中文"),
        new("pl-PL", "Polski"),
        new("pt-BR", "Português"),
        new("ru-RU", "Русский"),
        new("es-ES", "Español"),
        new("th-TH", "ไทย"),
        new("uk-UA", "Українська"),
        new("ur-PK", "اردو"),
        new("vi-VN", "Tiếng Việt")
    ];

    public static string CurrentCultureName { get; private set; } = "en-US";

    public static CultureInfo Culture => CultureInfo.CurrentUICulture;

    public static bool IsRightToLeft => Culture.TextInfo.IsRightToLeft;

    public static string FontFamily => CurrentCultureName switch
    {
        "ar-SA" or "ur-PK" => "NotoSansArabic",
        "bn-BD" => "NotoSansBengali",
        "hi-IN" => "NotoSansDevanagari",
        "th-TH" => "NotoSansThai",
        _ => "OpenSansRegular"
    };

    public static void Initialize()
    {
        var savedCulture = Preferences.Get(LanguagePreference, string.Empty);
        var cultureName = SupportedLanguages
            .Select(language => language.CultureName)
            .FirstOrDefault(name =>
                name.Equals(savedCulture, StringComparison.OrdinalIgnoreCase)
                || name.Split('-')[0].Equals(savedCulture?.Split('-').FirstOrDefault(), StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(cultureName))
        {
            var deviceCulture = CultureInfo.CurrentUICulture.Name;
            cultureName = SupportedLanguages
                .Select(language => language.CultureName)
                .FirstOrDefault(name =>
                    name.Equals(deviceCulture, StringComparison.OrdinalIgnoreCase)
                    || name.Split('-')[0].Equals(deviceCulture.Split('-')[0], StringComparison.OrdinalIgnoreCase))
                ?? "en-US";
        }

        ApplyCulture(cultureName);
    }

    public static void ApplyCulture(string cultureName)
    {
        var normalized = SupportedLanguages.Any(language =>
            language.CultureName.Equals(cultureName, StringComparison.OrdinalIgnoreCase))
            ? cultureName
            : "en-US";

        var culture = CultureInfo.GetCultureInfo(normalized);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CurrentCultureName = normalized;
        Preferences.Set(LanguagePreference, normalized);
    }

    public static string GetString(string key)
    {
        try
        {
            return Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
        }
        catch (MissingManifestResourceException)
        {
            return key;
        }
    }

    public static string GetString(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentUICulture, GetString(key), args);
}

