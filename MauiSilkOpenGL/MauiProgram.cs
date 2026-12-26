using Microsoft.Extensions.Logging;
#if DEBUG && MAUI_DEVFLOW
using Microsoft.Maui.DevFlow.Agent;
#endif

namespace MauiSilkOpenGL;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
#if ANDROID
		AndroidStartupLog.Info("MauiProgram.CreateMauiApp started");
#endif
#if DEBUG
		Console.WriteLine("[Startup] MauiProgram.CreateMauiApp started");
#endif
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
				fonts.AddFont("NotoSansArabic-Regular.ttf", "NotoSansArabic");
				fonts.AddFont("NotoSansBengali-Regular.ttf", "NotoSansBengali");
				fonts.AddFont("NotoSansDevanagari-Regular.ttf", "NotoSansDevanagari");
				fonts.AddFont("NotoSansThai-Regular.ttf", "NotoSansThai");
			});

#if DEBUG && MAUI_DEVFLOW
		builder.AddMauiDevFlowAgent();
#endif

#if DEBUG
		builder.Logging.AddDebug();
#endif

		var app = builder.Build();
#if ANDROID
		AndroidStartupLog.Info("MauiProgram.CreateMauiApp completed");
#endif
#if DEBUG
		Console.WriteLine("[Startup] MauiProgram.CreateMauiApp completed");
#endif
		return app;
	}
}
