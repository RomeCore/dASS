namespace LLMDesktopAssistant.Prompting.Footprints
{
	/// <summary>
	/// The estimated cost of one addon at one rung of the footprint ladder.
	/// </summary>
	/// <param name="Rung">The rung the estimate belongs to.</param>
	/// <param name="Tokens">The estimated token count, never negative.</param>
	public sealed record AddonFootprintEntry(AddonPromptRung Rung, int Tokens);
}
