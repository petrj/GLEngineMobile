namespace MauiSilkOpenGL;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new SplashPage())
		{
			Title = "GL Engine Demos",
			Width = 750,
			Height = 860,
			MinimumWidth = 600,
			MinimumHeight = 700
		};
	}
}
