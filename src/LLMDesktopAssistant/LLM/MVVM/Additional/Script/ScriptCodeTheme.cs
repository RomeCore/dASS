using TextMateSharp.Grammars;

namespace LLMDesktopAssistant.LLM.MVVM.Additional.Script
{
	/// <summary>
	/// The code theme for a script language, kept in step with the renderer's language map for the
	/// languages the script tools use.
	/// </summary>
	public static class ScriptCodeTheme
	{
		/// <summary>
		/// Gets the theme a script language is highlighted with.
		/// </summary>
		/// <param name="language">The highlighting language, or <see langword="null"/>.</param>
		public static ThemeName ForLanguage(string? language) => language?.ToLowerInvariant() switch
		{
			"python" or "py" => ThemeName.Dracula,
			"lua" => ThemeName.AtomOneLight,
			"bash" or "sh" or "zsh" => ThemeName.AtomOneDark,
			"powershell" or "ps1" => ThemeName.DimmedMonokai,
			"batch" or "bat" or "cmd" => ThemeName.DimmedMonokai,
			_ => ThemeName.DarkPlus
		};
	}
}
