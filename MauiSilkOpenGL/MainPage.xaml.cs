using System;
#if !ANDROID
using MauiSilkOpenGL.OpenGL;
#endif
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace MauiSilkOpenGL;

public partial class MainPage : ContentPage
{
    private const string ShowOnScreenControlsPreference = "ShowOnScreenControls";
    private const string TouchControlModePreference = "TouchControlMode";
    private static readonly Uri WebsiteUri = new("https://easy3dlabyrinth.petrjanousek.net/");
#if !ANDROID
    private readonly SilkGlWindow _glWindow = new();
#endif

    public MainPage()
    {
        InitializeComponent();
        Loaded += OnMainPageLoaded;
        FlowDirection = LocalizationManager.IsRightToLeft
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;
        ConfigureLanguagePicker();
#if ANDROID
        TouchControlModeOptions.IsVisible = true;
        ShowOnScreenControlsOptions.IsVisible = false;

        var legacyMode = Preferences.Get(ShowOnScreenControlsPreference, true)
            ? TouchControlMode.Buttons
            : TouchControlMode.None;
        var savedMode = Preferences.Get(TouchControlModePreference, (int)legacyMode);
        var selectedMode = Enum.IsDefined(typeof(TouchControlMode), savedMode)
            ? (TouchControlMode)savedMode
            : legacyMode;

        NoOnScreenControlsRadio.IsChecked = selectedMode == TouchControlMode.None;
        OnScreenButtonsRadio.IsChecked = selectedMode == TouchControlMode.Buttons;
        MultiTouchControlsRadio.IsChecked = selectedMode == TouchControlMode.MultiTouch;
#else
        ShowOnScreenControlsCheckBox.IsChecked = Preferences.Get(ShowOnScreenControlsPreference, true);
        ShowOnScreenControlsCheckBox.CheckedChanged += OnShowOnScreenControlsChanged;
#endif
#if !ANDROID
        _glWindow.RunningStateChanged += OnRunningStateChanged;
        _glWindow.Game.LevelCompleted += OnLevelCompleted;
#endif
        StartFromBeginningCheckBox.CheckedChanged += OnStartFromBeginningChanged;
        UpdateSavedLevelLabel();
#if DEBUG
        SpaceDemoBtn.IsVisible = true;
#endif
    }

    private void OnMainPageLoaded(object? sender, EventArgs e)
    {
#if ANDROID
        var focusOrder = new VisualElement[]
        {
            LaunchBtn,
            NoOnScreenControlsRadio,
            OnScreenButtonsRadio,
            MultiTouchControlsRadio,
            StartFromBeginningCheckBox,
            LanguagePicker,
            WebsiteLinkButton,
            SpaceDemoBtn
        };
        var focusableViews = focusOrder
            .Where(element => element.IsVisible)
            .Select(element => element.Handler?.PlatformView as Android.Views.View
                ?? throw new InvalidOperationException($"No Android view is available for {element.GetType().Name}."))
            .ToArray();

        for (var index = 0; index < focusableViews.Length; index++)
        {
            var current = focusableViews[index];
            current.Focusable = true;
            current.FocusableInTouchMode = true;
            if (current.Id < 0)
                current.Id = Android.Views.View.GenerateViewId();

            if (index > 0)
                current.NextFocusUpId = focusableViews[index - 1].Id;
            if (index < focusableViews.Length - 1)
            {
                var nextId = focusableViews[index + 1].Id;
                current.NextFocusDownId = nextId;
                current.NextFocusForwardId = nextId;
            }
        }
#endif
    }

    private void ConfigureLanguagePicker()
    {
        LanguagePicker.ItemsSource = LocalizationManager.SupportedLanguages.ToList();
        LanguagePicker.ItemDisplayBinding = new Binding(nameof(LanguageOption.NativeName));

        var selected = LocalizationManager.SupportedLanguages
            .ToList()
            .FindIndex(language =>
                language.CultureName.Equals(
                    LocalizationManager.CurrentCultureName,
                    StringComparison.OrdinalIgnoreCase));
        LanguagePicker.SelectedIndex = Math.Max(selected, 0);
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (sender is not Picker picker ||
            picker.SelectedIndex < 0 ||
            picker.SelectedItem is not LanguageOption language)
            return;

        if (language.CultureName.Equals(
                LocalizationManager.CurrentCultureName,
                StringComparison.OrdinalIgnoreCase))
            return;

        LocalizationManager.ApplyCulture(language.CultureName);
        var window = Window ?? Application.Current?.Windows.FirstOrDefault();
        if (window != null)
            window.Page = new AppShell();
    }

    private void OnShowOnScreenControlsChanged(object? sender, CheckedChangedEventArgs e) =>
        Preferences.Set(ShowOnScreenControlsPreference, e.Value);

    private void OnTouchControlModeChanged(object? sender, CheckedChangedEventArgs e)
    {
        if (!e.Value || sender is not RadioButton radioButton)
            return;

        var mode = radioButton == NoOnScreenControlsRadio
            ? TouchControlMode.None
            : radioButton == MultiTouchControlsRadio
                ? TouchControlMode.MultiTouch
                : TouchControlMode.Buttons;
        Preferences.Set(TouchControlModePreference, (int)mode);
    }

    private void OnStartFromBeginningChanged(object? sender, CheckedChangedEventArgs e) =>
        UpdateSavedLevelLabel();

    private void UpdateSavedLevelLabel() =>
        SavedLevelLabel.Text = LocalizationManager.GetString(
            "SavedLevelFormat",
            StartFromBeginningCheckBox.IsChecked ? 1 : GameProgressStore.SavedLevel);

    private void OnLevelCompleted(int nextLevel)
    {
        GameProgressStore.SaveLevel(nextLevel);
        MainThread.BeginInvokeOnMainThread(UpdateSavedLevelLabel);
    }

    private void OnLaunchClicked(object? sender, EventArgs e) => LaunchScene(GameSceneMode.Labyrinth);

    private void OnStartSpaceDemoClicked(object? sender, EventArgs e) => LaunchScene(GameSceneMode.SpaceDemo);

    private async void OnWebsiteLinkClicked(object? sender, EventArgs e)
    {
        if (!await Launcher.Default.TryOpenAsync(WebsiteUri))
            await DisplayAlertAsync("Unable to open website", WebsiteUri.ToString(), "OK");
    }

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
        var touchControlMode = NoOnScreenControlsRadio.IsChecked
            ? TouchControlMode.None
            : MultiTouchControlsRadio.IsChecked
                ? TouchControlMode.MultiTouch
                : TouchControlMode.Buttons;
        intent.PutExtra("touchControlMode", (int)touchControlMode);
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
#if !ANDROID
        _glWindow.Dispose();
#endif
    }
}
