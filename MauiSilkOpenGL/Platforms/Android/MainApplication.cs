using Android.App;
using Android.Runtime;

namespace MauiSilkOpenGL;

[Application]
public class MainApplication : MauiApplication
{
	public MainApplication(IntPtr handle, JniHandleOwnership ownership)
		: base(handle, ownership)
	{
	}

	public override void OnCreate()
	{
		AndroidStartupLog.Info("MainApplication.OnCreate before base");
		base.OnCreate();
		AndroidStartupLog.Info("MainApplication.OnCreate after base");
	}

	protected override MauiApp CreateMauiApp()
	{
		AndroidStartupLog.Info("MainApplication.CreateMauiApp started");
		var app = MauiProgram.CreateMauiApp();
		AndroidStartupLog.Info("MainApplication.CreateMauiApp completed");
		return app;
	}
}
