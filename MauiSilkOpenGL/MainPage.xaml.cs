using System;
using MauiSilkOpenGL.OpenGL;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace MauiSilkOpenGL;

public partial class MainPage : ContentPage
{
    private const string ShowOnScreenControlsPreference = "ShowOnScreenControls";
    private readonly SilkGlWindow _glWindow = new();

    public MainPage()
    {
        InitializeComponent();
        ShowOnScreenControlsCheckBox.IsChecked = Preferences.Get(ShowOnScreenControlsPreference, true);
        ShowOnScreenControlsCheckBox.CheckedChanged += OnShowOnScreenControlsChanged;
        _glWindow.RunningStateChanged += OnRunningStateChanged;
        _glWindow.Game.LevelCompleted += OnLevelCompleted;
        StartFromBeginningCheckBox.CheckedChanged += OnStartFromBeginningChanged;
        UpdateSavedLevelLabel();
#if DEBUG
        SpaceDemoBtn.IsVisible = true;
#endif
    }

    private void OnShowOnScreenControlsChanged(object? sender, CheckedChangedEventArgs e) =>
        Preferences.Set(ShowOnScreenControlsPreference, e.Value);

    private void OnStartFromBeginningChanged(object? sender, CheckedChangedEventArgs e) =>
        UpdateSavedLevelLabel();

    private void UpdateSavedLevelLabel() =>
        SavedLevelLabel.Text = $"Will start at Level {(StartFromBeginningCheckBox.IsChecked ? 1 : GameProgressStore.SavedLevel)}";

    private void OnLevelCompleted(int nextLevel)
    {
        GameProgressStore.SaveLevel(nextLevel);
        MainThread.BeginInvokeOnMainThread(UpdateSavedLevelLabel);
    }

    private void OnLaunchClicked(object? sender, EventArgs e) => LaunchScene(GameSceneMode.Labyrinth);

    private void OnStartSpaceDemoClicked(object? sender, EventArgs e) => LaunchScene(GameSceneMode.SpaceDemo);

    private void LaunchScene(GameSceneMode mode)
    {
        var startingLevel = StartFromBeginningCheckBox.IsChecked ? 1 : GameProgressStore.SavedLevel;

#if ANDROID
        var currentActivity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        if (currentActivity == null)
            return;

        if (mode == GameSceneMode.Labyrinth)
            GameProgressStore.SaveLevel(startingLevel);

        var intent = new Android.Content.Intent(currentActivity, typeof(Platforms.Android.OpenGlActivity));
        intent.PutExtra("sceneMode", (int)mode);
        intent.PutExtra("showOnScreenControls", ShowOnScreenControlsCheckBox.IsChecked);
        intent.PutExtra("startLevel", startingLevel);
        currentActivity.StartActivity(intent);
#else
        if (mode == GameSceneMode.Labyrinth)
            GameProgressStore.SaveLevel(startingLevel);

        _glWindow.SetSceneMode(mode);
        _glWindow.ShowOnScreenControls = ShowOnScreenControlsCheckBox.IsChecked;
        if (mode == GameSceneMode.Labyrinth)
            _glWindow.Game.StartAtLevel(startingLevel);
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
