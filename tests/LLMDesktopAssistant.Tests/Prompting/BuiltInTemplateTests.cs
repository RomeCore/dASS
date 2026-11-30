using LLMDesktopAssistant.Prompting.Management;

namespace LLMDesktopAssistant.Tests.Prompting
{
	/// <summary>
	/// Guards the built-in LLT resources: they are parsed when the application starts, so a syntax error
	/// breaks chat creation at run time and no compiler ever sees it.
	/// </summary>
	/// <remarks>
	/// The check goes through the real <see cref="TemplateAddonParser"/>, not a recovery parser: the editor's
	/// classifier is deliberately tolerant and would report nothing.
	/// </remarks>
	public class BuiltInTemplateTests
	{
		[Fact]
		public void AllEmbeddedTemplates_ParseWithTheRealParser()
		{
			var parser = new TemplateAddonParser();
			var scanned = new List<string>();
			var errors = new List<string>();

			foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				if (assembly.IsDynamic)
					continue;

				string[] resources;
				try
				{
					resources = assembly.GetManifestResourceNames();
				}
				catch
				{
					// A reflection-only assembly cannot be read; the runtime loader skips it too.
					continue;
				}

				foreach (var resource in resources.Where(name => name.EndsWith(".llt", StringComparison.Ordinal)))
				{
					using var stream = assembly.GetManifestResourceStream(resource);
					if (stream is null)
						continue;

					using var reader = new StreamReader(stream);
					var content = reader.ReadToEnd();
					scanned.Add(resource);

					try
					{
						_ = parser.Parse(content, "llt").ToList();
					}
					catch (Exception ex)
					{
						errors.Add($"{assembly.GetName().Name}/{resource}: {ex.Message}");
					}
				}
			}

			Assert.NotEmpty(scanned);
			Assert.Empty(errors);
		}
	}
}
