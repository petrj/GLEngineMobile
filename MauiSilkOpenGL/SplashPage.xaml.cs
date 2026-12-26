namespace MauiSilkOpenGL;

public partial class SplashPage : ContentPage
{
    private const double BarFullWidth = 240;
    private readonly CancellationTokenSource _cts = new();
    private bool _started;
    private bool _navigated;

    public SplashPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
#if DEBUG
        Console.WriteLine("[Startup] SplashPage.OnAppearing");
#endif
        if (_started)
            return;

        _started = true;
        try
        {
            await RunSplashSequenceAsync(_cts.Token);
#if DEBUG
            Console.WriteLine("[Startup] Splash sequence completed");
#endif
        }
        catch (OperationCanceledException)
        {
            // User skipped the splash screen early
        }
    }

    private async Task RunSplashSequenceAsync(CancellationToken ct)
    {
        var logoFade = LogoImage.FadeToAsync(1.0, 420, Easing.CubicOut);
        var logoScale = LogoImage.ScaleToAsync(1.0, 520, Easing.CubicOut);
        var titleFade = TitleGroup.FadeToAsync(1.0, 480, Easing.CubicOut);
        var titleSlide = TitleGroup.TranslateToAsync(0, 0, 480, Easing.CubicOut);

        await Task.WhenAll(logoFade, logoScale, titleFade, titleSlide);
        ct.ThrowIfCancellationRequested();

        // Smooth progress animation across ~1.4 seconds
        await AnimateProgressAsync(0, BarFullWidth * 0.48, 520, "Loading textures & shaders...", ct);
        await AnimateProgressAsync(BarFullWidth * 0.48, BarFullWidth * 0.85, 500, "Generating labyrinth...", ct);
        await AnimateProgressAsync(BarFullWidth * 0.85, BarFullWidth, 340, "Ready", ct);
        await Task.Delay(160, ct);

        await NavigateToMainAsync();
    }

    private async Task AnimateProgressAsync(double from, double to, uint durationMs, string status, CancellationToken ct)
    {
        StatusText.Text = status;
        var tcs = new TaskCompletionSource();
        var animation = new Animation(v => ProgressFill.WidthRequest = v, from, to, Easing.CubicInOut);
        animation.Commit(this, "SplashProgress", 16, durationMs, Easing.CubicInOut, (_, _) => tcs.TrySetResult());

        using var reg = ct.Register(() =>
        {
            this.AbortAnimation("SplashProgress");
            tcs.TrySetCanceled(ct);
        });

        await tcs.Task;
    }

    private async void OnSplashTapped(object? sender, TappedEventArgs e)
    {
        _cts.Cancel();
        this.AbortAnimation("SplashProgress");
        await NavigateToMainAsync();
    }

    private async Task NavigateToMainAsync()
    {
        if (_navigated)
            return;

        _navigated = true;
        try
        {
            await RootGrid.FadeToAsync(0, 260, Easing.CubicIn);
        }
        catch
        {
            // Continue navigation even if animation is interrupted
        }

        var window = Window ?? Application.Current?.Windows.FirstOrDefault();
        if (window != null)
            window.Page = new AppShell();
    }
}
