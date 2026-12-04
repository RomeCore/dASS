namespace LLMDesktopAssistant.Tools
{
	/// <summary>
	/// Composes <see cref="ToolBehaviour"/> sets without losing the declared value by accident.
	/// </summary>
	/// <remarks>
	/// A recomputer starts from <c>ctx.DeclaredBehaviour</c> and derives the resolved set through these
	/// two operations, so a flag it does not mention survives instead of being silently dropped.
	/// </remarks>
	public static class ToolBehaviourExtensions
	{
		/// <summary>
		/// Adds the given flags to the set.
		/// </summary>
		/// <param name="behaviour">The behaviour set to extend.</param>
		/// <param name="flags">The flags to add.</param>
		/// <returns>The extended set.</returns>
		public static ToolBehaviour With(this ToolBehaviour behaviour, ToolBehaviour flags) => behaviour | flags;

		/// <summary>
		/// Removes the given flags from the set.
		/// </summary>
		/// <param name="behaviour">The behaviour set to narrow.</param>
		/// <param name="flags">The flags to remove.</param>
		/// <returns>The narrowed set.</returns>
		public static ToolBehaviour Without(this ToolBehaviour behaviour, ToolBehaviour flags) =>
			behaviour & ~flags;
	}
}
