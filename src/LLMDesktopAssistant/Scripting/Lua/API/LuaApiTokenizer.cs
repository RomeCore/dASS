using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils.Language;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for token counting: <c>tokenizer.*</c>.
	/// </summary>
	/// <remarks>
	/// The counter holds no state - no vocabulary, no network, no model weights - so the part is a singleton
	/// rather than a chat-scoped one, and a script cannot observe another chat through it.
	/// </remarks>
	[LuaApi(chatScoped: false)]
	public class LuaApiTokenizer : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "tokenizer";

		/// <inheritdoc/>
		public override string Description => "Estimates how many tokens a text costs a model, from character classes alone - no vocabulary, no network and no model weights.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.tokenizer");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.tokenizer.description");

		/// <inheritdoc/>
		public override string? Namespace => "tokenizer";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- tokenizer - token counting

			Estimates how many tokens a text costs a model, without a vocabulary, a network call or model
			weights. Every character is classified into one class (Latin letter, digit, punctuation, CJK, ...)
			and each class is priced by a measured coefficient, so the cost is a single pass over the text.

			The estimate targets the median of current models: 6.9% mean error over 56 texts of prose, code and
			markup, where counting four characters per token scores 24.2%. It is not a measurement - for the
			median model it is within a few percent, for a single model its vocabulary can disagree by a factor
			of two.

			FUNCTIONS:

			--- tokenizer.heuristic_count(text) -> number
			  Estimated number of tokens in a text, counted heuristically without a vocabulary.
			  Parameters:
			    - text: string - the text to measure
			  Returns: number - the estimate; 0 for an empty string, never below 1 otherwise

			NOTES:
			  - Do not present the result as an exact token count. When a chat completion reports real usage,
			    that number is authoritative for the text that was actually sent.
			  - Cost is linear in the length and allocates nothing: milliseconds per 100 KB, so calling it once
				per message is fine.
			  - A run of spaces or tabs costs one token up to about 64 spaces (8 tabs), and above that roughly
				one token per 128 spaces - the rate the median modern vocabulary charges.
			  - Useful for deciding how much room a context has left: count the prompt components (skills,
			    tool schemas, instructions) and compare their sum with the model's context window.

			EXAMPLES:

			  print(tokenizer.heuristic_count("Hello, world!"))    -- 3
			  print(tokenizer.heuristic_count("Привет, мир!"))     -- 4
			  print(tokenizer.heuristic_count(""))                 -- 0

			  -- How much of the context window a block of text takes
			  local used = tokenizer.heuristic_count(block)
			  print(string.format("%d of %d tokens", used, window))
			""";

		/// <inheritdoc/>
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["heuristic_count"] = new LuaCallbackFunction(HeuristicCount);
			return null;
		}

		private static LuaTuple HeuristicCount(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("tokenizer.heuristic_count(text): at least 1 argument expected.");

			if (args[0] is not LuaString text)
				throw new LuaRuntimeException("tokenizer.heuristic_count(text): argument 1 must be a string (text).");

			return new LuaTuple(new LuaNumber(HeuristicTokenizer.Estimate(text.Value)));
		}
	}
}
