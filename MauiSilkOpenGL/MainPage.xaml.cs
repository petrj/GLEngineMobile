using System;
using MauiSilkOpenGL.OpenGL;

namespace MauiSilkOpenGL;

public partial class MainPage : ContentPage
{
    private readonly SilkGlWindow _glWindow = new();

    public MainPage()
    {
        InitializeComponent();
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

    private void OnRunningStateChanged(bool isRunning)
    {
        LaunchBtn.IsEnabled = !isRunning;
        Grid.SetColumnSpan(LaunchBtn, isRunning ? 1 : 2);
        StopBtn.IsVisible = isRunning;
        StopBtn.IsEnabled = isRunning;
#if DEBUG
        SpaceDemoBtn.IsEnabled = !isRunning;
#endif
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _glWindow.Dispose();
    }
}
