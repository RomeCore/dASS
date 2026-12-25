using LLMDesktopAssistant.Startup;

namespace LLMDesktopAssistant.Desktop
{
	public class DesktopApp : App
	{
		protected override IStartupSplashHandle? CreateSplashContent()
		{
			return new SplashWindow();
		}
	}
}
