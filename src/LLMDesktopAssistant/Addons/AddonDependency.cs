namespace LLMDesktopAssistant.Addons
{
	/// <summary>
	/// A single dependency entry: the addon name and optional version restrictions.
	/// </summary>
	public readonly record struct AddonDependency(string DependencyName, AddonVersionRestrictions? VersionRestrictions)
	{
		/// <summary>
		/// Parses a dependency entry.
		/// </summary>
		/// <param name="dependencyString">The dependency string to parse.</param>
		/// <returns>The parsed dependency.</returns>
		public static AddonDependency Parse(string dependencyString)
			=> AddonVersionRestrictions.ParseDependency(dependencyString);

		/// <summary>
		/// Attempts to parse a dependency entry without throwing.
		/// </summary>
		/// <param name="dependencyString">The dependency string to parse.</param>
		/// <param name="dependency">The parsed dependency or null when parsing fails.</param>
		/// <returns>True when the string was parsed; otherwise false.</returns>
		public static bool TryParse(string dependencyString, out AddonDependency? dependency)
			=> AddonVersionRestrictions.TryParseDependency(dependencyString, out dependency);

		/// <summary>
		/// Formats the dependency back as the frontmatter expression it was parsed from.
		/// </summary>
		/// <returns>The name followed by the version restrictions, when present.</returns>
		public override string ToString()
		{
			if (VersionRestrictions is null)
				return DependencyName;
			return DependencyName + VersionRestrictions.ToString();
		}
	}
}
