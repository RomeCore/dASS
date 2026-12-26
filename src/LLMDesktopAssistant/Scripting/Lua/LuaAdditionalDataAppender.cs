using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.Utils.Attachments;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The three host-facing append calls of the Lua data API: they share the dispatch between an attachable handle
	/// and a custom value, and the rule that the call returns the <c>additional_data</c> handle of what is now
	/// attached.
	/// </summary>
	internal static class LuaAdditionalDataAppender
	{
		/// <summary>
		/// Appends one attachable handle or one custom value to the host.
		/// </summary>
		/// <param name="host">The chat, message or tool call to append to.</param>
		/// <param name="dispatcher">The dispatcher that turns an attachable handle into its payload.</param>
		/// <param name="value">The handle or value the script passed.</param>
		/// <param name="options">The options table, or <c>nil</c>.</param>
		/// <param name="hostKind">The host, which decides the surfaces the payload may use.</param>
		/// <param name="call">The Lua call being executed, for error messages.</param>
		/// <returns>The <c>additional_data</c> handle of the attached entry.</returns>
		public static LuaUserData AppendData(IChatAttachmentHost host, LuaDataAttachmentDispatcher dispatcher,
			LuaValue value, LuaValue options, LuaAttachmentHostKind hostKind, string call)
		{
			if (value.IsNil)
				throw new LuaRuntimeException($"{call}: argument 1 (value) must be an attachable handle or a value, got nil.");

			var parsed = LuaAttachmentDataOptions.Parse(options, call);
			AdditionalChatData item;

			// Only a handle that implements the marker interface is attachable; anything else is data.
			if (value.TryUnwrapUserData() is IChatAttachment attachable)
			{
				var payload = dispatcher.TryResolve(attachable) ?? throw dispatcher.CreateError(attachable, call);
				item = parsed.Apply(payload, hostKind, call);
			}
			else
			{
				var data = new LuaValueAdditionalData { Value = LuaValueAdditionalData.ToBson(value) };
				item = parsed.Apply(data, hostKind, call);
			}

			// Re-appending a payload under its own key would replace and dispose the live object itself.
			if (!LuaAttachmentDataOptions.IsAlreadyAttached(host, item))
				host.AddAttachment(item);

			// The handle names the entry that is in the host now: the newly added item or the twin the append kept.
			var entry = LuaAttachmentListing.Collect(host).FirstOrDefault(existing => LuaAttachmentListing.IsSameEntry(existing, item))
				?? item;

			return LuaAdditionalData.Wrap(host, entry);
		}

		/// <summary>
		/// Appends one part to the host and returns the <c>additional_data</c> handle of the entry.
		/// </summary>
		/// <param name="host">The chat, message or tool call to append to.</param>
		/// <param name="spec">The spec table the script passed.</param>
		/// <param name="call">The Lua call being executed, for error messages.</param>
		/// <returns>The <c>additional_data</c> handle of the part.</returns>
		public static LuaUserData AppendPart(IChatAttachmentHost host, LuaValue spec, string call)
		{
			var part = LuaAttachmentPartAppender.Append(host, spec, call);
			return LuaAdditionalData.Wrap(host, part);
		}
	}
}
