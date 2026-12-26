using Android.App;
using Android.Content.PM;
using Android.OS;

namespace MauiSilkOpenGL;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		AndroidStartupLog.Info("MainActivity.OnCreate before base");
		base.OnCreate(savedInstanceState);
		AndroidStartupLog.Info("MainActivity.OnCreate after base");
	}
}
