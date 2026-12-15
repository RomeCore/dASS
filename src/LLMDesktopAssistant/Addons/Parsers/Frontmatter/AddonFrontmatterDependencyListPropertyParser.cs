using System.Diagnostics.CodeAnalysis;
using LLMDesktopAssistant.StructuredValues;
using LLMDesktopAssistant.StructuredValues.Const;

namespace LLMDesktopAssistant.Addons.Parsers.Frontmatter
{
	/// <summary>
	/// Parses a dependency list frontmatter property, e.g. 'dependencies' or 'optional-dependencies'.
	/// Accepts both scalar ('name >=1.0.0') and array forms, each entry parsed as an <see cref="AddonDependency"/>.
	/// </summary>
	public class AddonFrontmatterDependencyListPropertyParser : AddonFrontmatterPropertyParser<ImmutableList<AddonDependency>>
	{
		public static AddonFrontmatterDependencyListPropertyParser Instance { get; } = new();

		public override bool TryParse(ConstNodeValue value, ref AddonDiagnostic? diagnostic, bool require,
			[NotNullWhen(true)] out ImmutableList<AddonDependency> result)
		{
			var builder = ImmutableList.CreateBuilder<AddonDependency>();

			switch (value)
			{
				case ConstNodeArrayValue arrayValue:
					foreach (var item in arrayValue.Items)
					{
						var str = item.AsString();
						if (string.IsNullOrWhiteSpace(str))
							continue;

						if (!AddonDependency.TryParse(str, out var dependency) || dependency is null)
						{
							result = [];
							diagnostic = AddonDiagnostic.Combine(diagnostic, new AddonDiagnostic
							{
								IsFatal = require,
								Messages = [$"Invalid dependency '{str}'"]
							});
							return false;
						}
						builder.Add(dependency.Value);
					}
					result = builder.ToImmutable();
					return true;

				case ConstNodeStringValue strValue when !string.IsNullOrWhiteSpace(strValue.Value):
					if (!AddonDependency.TryParse(strValue.Value, out var single) || single is null)
					{
						result = [];
						diagnostic = AddonDiagnostic.Combine(diagnostic, new AddonDiagnostic
						{
							IsFatal = require,
							Messages = [$"Invalid dependency '{strValue.Value}'"]
						});
						return false;
					}
					result = [single.Value];
					return true;

				default:
					result = [];
					diagnostic = AddonDiagnostic.Combine(diagnostic, new AddonDiagnostic
					{
						IsFatal = require,
						Messages = ["Expected a dependency or a list of dependencies"]
					});
					return false;
			}
		}
	}
}
