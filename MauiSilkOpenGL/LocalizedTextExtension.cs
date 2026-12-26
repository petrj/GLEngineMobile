namespace MauiSilkOpenGL;

[ContentProperty(nameof(Key))]
public sealed class LocalizedTextExtension : IMarkupExtension
{
    public string Key { get; set; } = string.Empty;

    public object ProvideValue(IServiceProvider serviceProvider) =>
        LocalizationManager.GetString(Key);
}
