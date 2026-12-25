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
			Title = "Easy 3D Labyrinth",
			Width = 750,
			Height = 860,
			MinimumWidth = 600,
			MinimumHeight = 700
		};
	}
}
