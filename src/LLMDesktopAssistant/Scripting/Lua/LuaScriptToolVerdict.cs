using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The completion verdict a Lua tool script recorded with <c>tool_call:complete()</c>, kept as a temporary,
	/// invisible attachment on the call.
	/// </summary>
	/// <remarks>
	/// The presence of the item is what "the script decided" means: the first verdict wins, and the tool engines
	/// read it back to build their execution result. The item is temporary, so it never reaches the database and
	/// a reloaded call reads its outcome from the status alone.
	/// </remarks>
	public class LuaScriptToolVerdict : AdditionalChatData
	{
		/// <summary>
		/// Gets or sets whether the script reported the call as successful.
		/// </summary>
		public bool Success { get; set; } = true;

		/// <summary>
		/// Initializes an invisible, temporary verdict item.
		/// </summary>
		public LuaScriptToolVerdict()
		{
			IsTemporary = true;
			IsVisible = false;
		}

		/// <summary>
		/// Finds the verdict recorded on the call, or <see langword="null"/> when the script recorded none.
		/// </summary>
		/// <param name="call">The call to inspect.</param>
		/// <returns>The verdict item, or <see langword="null"/>.</returns>
		public static LuaScriptToolVerdict? Find(IToolCall call)
			=> call.GetAttachments().OfType<LuaScriptToolVerdict>().FirstOrDefault();

		/// <summary>
		/// Records the script's verdict on the call; a verdict already recorded is kept.
		/// </summary>
		/// <param name="call">The call to update.</param>
		/// <param name="success">Whether the script reported the call as successful.</param>
		public static void Record(IToolCall call, bool success)
		{
			if (Find(call) is not null)
				return;

			call.AddAttachment(new LuaScriptToolVerdict { Success = success });
		}

		/// <summary>
		/// Turns the recorded verdict into the main executor's result: a call without a verdict is a failure.
		/// </summary>
		/// <param name="call">The call to read.</param>
		/// <returns><see langword="true"/> when the script reported success.</returns>
		public static bool Succeeded(IToolCall call) => Find(call)?.Success == true;
	}
}
