namespace MauiSilkOpenGL;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();
		FlowDirection = LocalizationManager.IsRightToLeft
			? FlowDirection.RightToLeft
			: FlowDirection.LeftToRight;
	}
}
