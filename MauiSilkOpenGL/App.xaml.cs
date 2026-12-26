namespace MauiSilkOpenGL;

public partial class App : Application
{
	public App()
	{
		LocalizationManager.Initialize();
		Resources["AppFontFamily"] = LocalizationManager.FontFamily;
		InitializeComponent();
#if ANDROID
		AndroidStartupLog.Info("App constructed");
#endif
#if DEBUG
		Console.WriteLine("[Startup] App constructed");
#endif
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
#if ANDROID
		AndroidStartupLog.Info("App.CreateWindow started");
#endif
#if DEBUG
		Console.WriteLine("[Startup] CreateWindow started");
#endif
		return new Window(new SplashPage())
		{
			Title = LocalizationManager.GetString("AppName"),
			Width = 750,
			Height = 860,
			MinimumWidth = 600,
			MinimumHeight = 700
		};
	}
}
