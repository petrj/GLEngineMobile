using System;
using MauiSilkOpenGL.OpenGL;

namespace MauiSilkOpenGL;

public partial class MainPage : ContentPage
{
    private readonly SilkGlWindow _glWindow = new();
    private GameSceneMode _selectedMode = GameSceneMode.Labyrinth;

    public MainPage()
    {
        InitializeComponent();
        _glWindow.StatsUpdated += OnStatsUpdated;
        _glWindow.StateChanged += OnStateChanged;
        _glWindow.RunningStateChanged += OnRunningStateChanged;
        if (DeviceInfo.Platform == DevicePlatform.Android)
            ThreadInfoLabel.Text = "Android native OpenGL ES surface";
        UpdateSceneSelection();
    }

    private void OnLabyrinthSelected(object? sender, EventArgs e) => SelectScene(GameSceneMode.Labyrinth);
    private void OnSpaceSelected(object? sender, EventArgs e) => SelectScene(GameSceneMode.SpaceDemo);

    private void SelectScene(GameSceneMode mode)
    {
        _selectedMode = mode;
        _glWindow.SetSceneMode(mode);
        UpdateSceneSelection();
    }

    private void UpdateSceneSelection()
    {
        var spaceSelected = _selectedMode == GameSceneMode.SpaceDemo;
        LabyrinthBtn.BackgroundColor = spaceSelected ? Color.FromArgb("#334155") : Color.FromArgb("#2563EB");
        SpaceBtn.BackgroundColor = spaceSelected ? Color.FromArgb("#2563EB") : Color.FromArgb("#334155");
        LaunchBtn.Text = spaceSelected ? "Explore SpaceDemo" : "Play Labyrinth";
        SceneTitle.Text = spaceSelected ? "SpaceDemo" : "Easy 3D Labyrinth";
        SceneDescription.Text = spaceSelected
            ? "Watch the Enterprise orbit Earth, explore the Moon, and view the star field."
            : "Find the diamonds. Unlock the exit. Reach the next level.";
        ThreadInfoLabel.Text = spaceSelected
            ? "Controls: WASD / arrows rotate view; Q/E zoom"
            : "Controls: W/S move, A/D turn, Q/E strafe";
        RestartBtn.IsVisible = !spaceSelected;
        StatusLabel.Text = spaceSelected ? "SpaceDemo ready" : "Collect every diamond to unlock the exit";
    }

    private void OnLaunchClicked(object? sender, EventArgs e)
    {
#if ANDROID
        var currentActivity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        if (currentActivity == null)
        {
            StatusLabel.Text = "Android activity is not available";
            return;
        }

        var intent = new Android.Content.Intent(currentActivity, typeof(Platforms.Android.OpenGlActivity));
        intent.PutExtra("sceneMode", (int)_selectedMode);
        currentActivity.StartActivity(intent);
#else
        _glWindow.SetSceneMode(_selectedMode);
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

    private void OnForwardClicked(object? sender, EventArgs e)
    {
        if (_selectedMode == GameSceneMode.SpaceDemo)
            _glWindow.Space.Rotate(0, -5f);
        else
            _glWindow.Game.MoveForward(0.18f);
    }

    private void OnBackwardClicked(object? sender, EventArgs e)
    {
        if (_selectedMode == GameSceneMode.SpaceDemo)
            _glWindow.Space.Rotate(0, 5f);
        else
            _glWindow.Game.MoveForward(-0.18f);
    }

    private void OnLeftClicked(object? sender, EventArgs e)
    {
        if (_selectedMode == GameSceneMode.SpaceDemo)
            _glWindow.Space.Rotate(-8f, 0);
        else
            _glWindow.Game.Rotate(12f);
    }

    private void OnRightClicked(object? sender, EventArgs e)
    {
        if (_selectedMode == GameSceneMode.SpaceDemo)
            _glWindow.Space.Rotate(8f, 0);
        else
            _glWindow.Game.Rotate(-12f);
    }

    private void OnZoomInClicked(object? sender, EventArgs e) => _glWindow.Space.Zoom(-2f);
    private void OnZoomOutClicked(object? sender, EventArgs e) => _glWindow.Space.Zoom(2f);
    private void OnRestartClicked(object? sender, EventArgs e) => _glWindow.Game.Restart();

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
