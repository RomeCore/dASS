namespace LLMDesktopAssistant.Addons.Search
{
	/// <summary>
	/// The lookup state of one addon requested by name through the addon tools.
	/// </summary>
	public enum AddonInfoState
	{
		/// <summary>
		/// The addon is not present in the available addon set at all (for example, its pack is disabled
		/// or its file is outside the scanned folders).
		/// </summary>
		NotInSet,

		/// <summary>
		/// The addon exists in the available set, has no fatal diagnostic and is enabled for the
		/// requesting agent or chat, so its details can be shown.
		/// </summary>
		Found,

		/// <summary>
		/// The addon exists in the available set but carries a fatal diagnostic, so it cannot be used.
		/// </summary>
		Fatal,

		/// <summary>
		/// The addon exists in the available set without a fatal diagnostic but the effective set of the
		/// requesting agent or chat does not contain it (it is disabled in the settings).
		/// </summary>
		Disabled
	}

	/// <summary>
	/// The result of looking one addon up by name: its state, the rendered details when the addon is
	/// usable, and the diagnostic the addon carries, if any.
	/// </summary>
	public sealed record AddonInfoResult(AddonInfoState State, string? Body = null, AddonDiagnostic? Diagnostic = null)
	{
		/// <summary>
		/// Creates a result for an addon that is not present in the available set.
		/// </summary>
		public static AddonInfoResult NotInSet() => new(AddonInfoState.NotInSet);

		/// <summary>
		/// Creates a result for an addon that is available and enabled.
		/// </summary>
		public static AddonInfoResult Found(string body, AddonDiagnostic? diagnostic)
			=> new(AddonInfoState.Found, body, diagnostic);

		/// <summary>
		/// Creates a result for an addon with a fatal diagnostic.
		/// </summary>
		public static AddonInfoResult Fatal(AddonDiagnostic? diagnostic)
			=> new(AddonInfoState.Fatal, Diagnostic: diagnostic);

		/// <summary>
		/// Creates a result for an addon that is present in the available set but disabled for the
		/// requesting agent or chat.
		/// </summary>
		public static AddonInfoResult Disabled(AddonDiagnostic? diagnostic)
			=> new(AddonInfoState.Disabled, Diagnostic: diagnostic);
	}
}
