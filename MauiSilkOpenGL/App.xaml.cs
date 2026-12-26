namespace MauiSilkOpenGL;

public partial class App : Application
{
	public App()
	{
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
			Title = "Easy 3D Labyrinth",
			Width = 750,
			Height = 860,
			MinimumWidth = 600,
			MinimumHeight = 700
		};
	}
}
