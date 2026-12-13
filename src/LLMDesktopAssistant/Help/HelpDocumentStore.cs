using System.Reflection;
using System.Text.RegularExpressions;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Help
{
	/// <summary>
	/// One markdown document of the built-in help, in a single locale.
	/// </summary>
	/// <param name="Path">The document path inside the help folder, for example 'chat/agents'.</param>
	/// <param name="Locale">The locale code, or an empty string for the neutral document.</param>
	/// <param name="Content">The markdown content.</param>
	public sealed record HelpDocumentResource(string Path, string Locale, string Content);

	/// <summary>
	/// Loads the built-in help documentation from embedded resources.
	/// </summary>
	/// <remarks>
	/// Documents are embedded with the logical name prefix <c>HelpDocs.</c>. Localized variants use the
	/// <c>name.&lt;locale&gt;.md</c> naming convention (for example <c>chat.ru-RU.md</c>); the store reports every
	/// variant as its own <see cref="HelpDocumentResource"/> and leaves the locale choice to the viewer.
	/// </remarks>
	[Service]
	public partial class HelpDocumentStore
	{
		/// <summary>
		/// The prefix of the embedded help documentation resources.
		/// </summary>
		public const string ResourcePrefix = "HelpDocs.";

		private readonly Assembly _assembly;
		private readonly Dictionary<string, Dictionary<string, string>> _contentByPath = new(StringComparer.Ordinal);

		/// <summary>
		/// Gets the base URI, with a trailing slash, that relative image links of an embedded document resolve against.
		/// </summary>
		public string ImageBaseUri => $"avares://{_assembly.GetName().Name}/Assets/help/";

		/// <summary>
		/// Initializes a new instance of the <see cref="HelpDocumentStore"/> class.
		/// </summary>
		/// <param name="assembly">The assembly whose embedded help resources are loaded, or <see langword="null"/> to use the current assembly.</param>
		public HelpDocumentStore(Assembly? assembly = null)
		{
			_assembly = assembly ?? Assembly.GetExecutingAssembly();
			LoadResources();
		}

		/// <summary>
		/// Gets every embedded document, one resource per locale variant.
		/// </summary>
		public IEnumerable<HelpDocumentResource> GetDocuments()
		{
			foreach (var (path, byLocale) in _contentByPath)
				foreach (var (locale, content) in byLocale)
					yield return new HelpDocumentResource(path, locale, content);
		}

		private void LoadResources()
		{
			foreach (var resourceName in _assembly.GetManifestResourceNames()
				.Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
				.OrderBy(n => n, StringComparer.Ordinal))
			{
				using var stream = _assembly.GetManifestResourceStream(resourceName);
				if (stream == null)
					continue;

				using var reader = new StreamReader(stream);
				var content = reader.ReadToEnd();

				if (!TryParseResourceName(resourceName, out var path, out var locale))
					continue;

				if (!_contentByPath.TryGetValue(path, out var byLocale))
				{
					byLocale = new Dictionary<string, string>(StringComparer.Ordinal);
					_contentByPath[path] = byLocale;
				}

				byLocale[locale] = content;
			}
		}

		private static bool TryParseResourceName(string resourceName, out string path, out string locale)
		{
			var relative = resourceName[ResourcePrefix.Length..].Replace('\\', '/');
			var segments = relative.Split('/');
			var fileName = segments[^1];
			var baseName = fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
				? fileName[..^3]
				: fileName;

			var match = LocaleSuffixRegex().Match(baseName);
			if (match.Success)
			{
				baseName = match.Groups[1].Value;
				locale = match.Groups[2].Value;
			}
			else
			{
				locale = string.Empty;
			}

			segments[^1] = baseName;
			path = string.Join('/', segments);
			return path.Length > 0;
		}

		[GeneratedRegex(@"^(.+)\.([a-z]{2}(?:-[A-Z]{2})?)$")]
		private static partial Regex LocaleSuffixRegex();
	}
}
