using System.Reflection;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Tests.Localization;

public class LocFileProductionTests
{
	private static readonly Assembly CoreAssembly = typeof(Locale).Assembly;

	private static IEnumerable<string> GetProductionLocFiles()
	{
		return CoreAssembly.GetManifestResourceNames()
			.Where(n => n.EndsWith(".loc", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void Parse_AllProductionLocFiles()
	{
		var files = GetProductionLocFiles().ToArray();

		Assert.NotEmpty(files);

		foreach (var name in files)
		{
			using var stream = CoreAssembly.GetManifestResourceStream(name);
			Assert.NotNull(stream);

			using var reader = new StreamReader(stream);
			var document = LocFileParser.Parse(reader.ReadToEnd());

			Assert.NotEmpty(document.Entries);
		}
	}

	[Fact]
	public void AddonDiagnosticKeys_CoverEveryDiagnosticCode()
	{
		// The card builds its chip label as addon.diagnostic.{enum name in lower case} and falls back to the
		// bare enum name, so a renamed or added code shows 'MissingFrontmatterName' instead of a label.
		var keysByLocale = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

		foreach (var name in GetProductionLocFiles().Where(n => n.EndsWith(".addon.loc", StringComparison.OrdinalIgnoreCase)))
		{
			using var stream = CoreAssembly.GetManifestResourceStream(name);
			Assert.NotNull(stream);

			using var reader = new StreamReader(stream);
			var document = LocFileParser.Parse(reader.ReadToEnd());

			if (!keysByLocale.TryGetValue(document.Locale, out var keys))
			{
				keys = new HashSet<string>(StringComparer.Ordinal);
				keysByLocale[document.Locale] = keys;
			}

			keys.UnionWith(document.Entries.Keys);
		}

		Assert.NotEmpty(keysByLocale);

		foreach (var (locale, keys) in keysByLocale)
		{
			foreach (var flag in Enum.GetValues<AddonDiagnosticCode>())
			{
				if (flag == AddonDiagnosticCode.None)
					continue;

				var key = $"addon.diagnostic.{flag.ToString().ToLowerInvariant()}";
				Assert.True(keys.Contains(key), $"Locale '{locale}' has no '{key}' for diagnostic '{flag}'.");
			}
		}
	}

	[Fact]
	public void Keys_AreUniqueAcrossFilesOfSameLocale()
	{
		var keysByLocale = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

		foreach (var name in GetProductionLocFiles())
		{
			using var stream = CoreAssembly.GetManifestResourceStream(name);
			Assert.NotNull(stream);

			using var reader = new StreamReader(stream);
			var document = LocFileParser.Parse(reader.ReadToEnd());

			if (!keysByLocale.TryGetValue(document.Locale, out var keys))
			{
				keys = new HashSet<string>(StringComparer.Ordinal);
				keysByLocale[document.Locale] = keys;
			}

			foreach (var key in document.Entries.Keys)
			{
				Assert.True(
					keys.Add(key),
					$"Duplicate key '{key}' across .loc files of locale '{document.Locale}'.");
			}
		}
	}
}
