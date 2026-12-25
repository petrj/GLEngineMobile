using System;
using MauiSilkOpenGL.OpenGL;

namespace MauiSilkOpenGL;

public partial class MainPage : ContentPage
{
    private readonly SilkGlWindow _glWindow = new();

    public MainPage()
    {
        InitializeComponent();
        _glWindow.StatsUpdated += OnStatsUpdated;
        _glWindow.StateChanged += OnStateChanged;
        _glWindow.RunningStateChanged += OnRunningStateChanged;
#if DEBUG
        SpaceDemoBtn.IsVisible = true;
#endif
    }

    private void OnLaunchClicked(object? sender, EventArgs e) => LaunchScene(GameSceneMode.Labyrinth);

    private void OnStartSpaceDemoClicked(object? sender, EventArgs e) => LaunchScene(GameSceneMode.SpaceDemo);

    private void LaunchScene(GameSceneMode mode)
    {
#if ANDROID
        var currentActivity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        if (currentActivity == null)
        {
            StatusLabel.Text = "Android activity is not available";
            return;
        }

        var intent = new Android.Content.Intent(currentActivity, typeof(Platforms.Android.OpenGlActivity));
        intent.PutExtra("sceneMode", (int)mode);
        currentActivity.StartActivity(intent);
#else
        _glWindow.SetSceneMode(mode);
        _glWindow.Launch();
#endif
    }

    private void OnStopClicked(object? sender, EventArgs e)
    {
#if ANDROID
        StatusLabel.Text = "Use Back or Close in the game to return";
#else
        _glWindow.Stop();
#endif
    }

    private void OnStatsUpdated(WindowStats stats)
    {
        FpsLabel.Text = $"{stats.Fps:F1} FPS ({stats.FrameTimeMs:F2} ms/frame)";
        ResolutionLabel.Text = $"{stats.Width} x {stats.Height} px";
        StatusLabel.Text = stats.State;
        StatusLabel.TextColor = Color.FromArgb("#16A34A");
    }

    private void OnStateChanged(string state) => StatusLabel.Text = state;

    private void OnRunningStateChanged(bool isRunning)
    {
        LaunchBtn.IsEnabled = !isRunning;
        StopBtn.IsEnabled = isRunning;
#if DEBUG
        SpaceDemoBtn.IsEnabled = !isRunning;
#endif
        StatusLabel.TextColor = isRunning ? Color.FromArgb("#16A34A") : Color.FromArgb("#EAB308");
        if (!isRunning)
        {
            FpsLabel.Text = "-- FPS (-- ms/frame)";
            ResolutionLabel.Text = "-- x --";
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _glWindow.Dispose();
    }
}
