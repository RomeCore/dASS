using LLMDesktopAssistant.Addons.Loading;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Utils.Patterns;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// The locator that finds memory block addons (<c>BLOCK.md</c> inside <c>memory/&lt;name&gt;/</c>).
	/// </summary>
	[Service(typeof(IAddonFileLocator<MemoryBlockInfo>))]
	public class MemoryBlockFileLocator : AddonFileLocatorBase<MemoryBlockInfo>
	{
		private static readonly GlobPatternMask ImpactMask = new()
		{
			IsWhiteList = true,
			Patterns = [GlobPattern.Parse("BLOCK.*", GlobPathMatcher.DefaultOptions | GlobOptions.NoPrefix),
				GlobPattern.Parse("data/**/*", GlobPathMatcher.DefaultOptions | GlobOptions.NoPrefix)]
		};

		public override string[] Folders => ["memory"];

		public override string[] Extensions => [".md"];

		public override bool AllowShortFormat => false;

		public override string? FullFormatName => "BLOCK";

		public override GlobPatternMask? ImpactPathMask => ImpactMask;
	}
}
