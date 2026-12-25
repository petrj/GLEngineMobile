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
            return;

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
#if !ANDROID
        _glWindow.Stop();
#endif
    }

    private void OnStatsUpdated(WindowStats stats)
    {
        FpsLabel.Text = $"{stats.Fps:F1} FPS";
        ResolutionLabel.Text = $"{stats.Width} x {stats.Height} px";
    }

    private void OnRunningStateChanged(bool isRunning)
    {
        LaunchBtn.IsEnabled = !isRunning;
        StopBtn.IsEnabled = isRunning;
#if DEBUG
        SpaceDemoBtn.IsEnabled = !isRunning;
#endif
        if (!isRunning)
        {
            FpsLabel.Text = "-- FPS";
            ResolutionLabel.Text = "-- x --";
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _glWindow.Dispose();
    }
}
