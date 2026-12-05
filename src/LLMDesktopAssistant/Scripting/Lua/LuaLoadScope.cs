namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The state of one script load: which script is running, which namespace it may write into, and what the guard
	/// observed while it ran.
	/// </summary>
	/// <remarks>
	/// The read attribution lives here too, because it has to survive the whole body: value reads are reported at
	/// once, namespace-table reads are held back until the load ends so the precise line wins.
	/// </remarks>
	public sealed record LuaLoadScope(string OwnerKey, LuaNamespace Target, HashSet<string> Written,
		Dictionary<LuaNamespace, HashSet<string>> Touched, IReadOnlyList<string> Dependencies)
	{
		/// <summary>
		/// Gets the owners already reported through a precise value read, which makes a namespace-table line redundant.
		/// </summary>
		public HashSet<string> ReportedOwners { get; } = new(StringComparer.Ordinal);

		/// <summary>
		/// Gets the namespace-table reads held back until the load ends.
		/// </summary>
		public List<(string KeyPath, List<string> Owners)> NamespaceReads { get; } = [];
	}
}
