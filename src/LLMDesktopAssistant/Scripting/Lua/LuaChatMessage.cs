using System.Runtime.CompilerServices;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional.Context;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// A curated, mutable Lua handle over a <see cref="BranchedMessage"/>, exposed to Lua as the
	/// <c>chat_message</c> userdata returned by <c>dass.chat.get_messages()</c>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Deliberately a hand-written surface rather than a raw reflection proxy over the domain model: reading and
	/// writing <see cref="Content"/>, <see cref="Error"/> and <see cref="DisabledForAgents"/> is the whole point, while
	/// tool calls, agent tasks and the underlying <see cref="BranchedMessage"/> must stay hidden.
	/// </para>
	/// <para>
	/// Handles are cached per <see cref="BranchedMessage"/>, so two <c>get_messages()</c> results return the same
	/// userdata for the same message and Lua identity comparison keeps working.
	/// </para>
	/// </remarks>
	public sealed class LuaChatMessage
	{
		private static readonly ConditionalWeakTable<BranchedMessage, LuaChatMessage> _cache = [];

		/// <summary>
		/// Wraps a branched message into a <c>chat_message</c> userdata, reusing the cached handle when one exists.
		/// </summary>
		[LuaHidden]
		public static LuaUserData Wrap(BranchedMessage message, LuaDataAttachmentDispatcher dispatcher)
		{
			var handle = _cache.GetValue(message, m => new LuaChatMessage(m, dispatcher));
			return new LuaUserData(handle, "chat_message")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaChatMessage))
			};
		}

		[LuaHidden]
		public BranchedMessage Message { get; }

		private readonly LuaDataAttachmentDispatcher _dispatcher;

		private LuaChatMessage(BranchedMessage message, LuaDataAttachmentDispatcher dispatcher)
		{
			Message = message;
			_dispatcher = dispatcher;
		}

		// === Read/write ===

		public string Content
		{
			get => Message.Message.Content;
			set => Message.Message.Content = value ?? string.Empty;
		}

		public string? ReasoningSignature
		{
			get => (Message.Message as AssistantMessage)?.ReasoningSignature;
			set
			{
				if (Message.Message is not AssistantMessage assistant)
					throw new LuaRuntimeException("chat_message.reasoning_signature can only be set on assistant messages");
				assistant.ReasoningSignature = value;
			}
		}

		public string? ReasoningContent
		{
			get => (Message.Message as AssistantMessage)?.ReasoningContent;
			set
			{
				if (Message.Message is not AssistantMessage assistant)
					throw new LuaRuntimeException("chat_message.reasoning_content can only be set on assistant messages");
				assistant.ReasoningContent = value;
			}
		}

		public string? Error
		{
			get => Message.Message.Error?.Value;
			set => Message.Message.Error = string.IsNullOrEmpty(value) ? null : Locale.GetConstKey(value);
		}

		public bool DisabledForAgents
		{
			get => Message.Message.IsDisabledForAgents;
			set => Message.Message.IsDisabledForAgents = value;
		}

		// === Read-only ===

		public string Role
		{
			get
			{
				var name = Message.Message.GetType().Name;
				if (name.EndsWith("Message", StringComparison.Ordinal))
					name = name[..^"Message".Length];
				return name.ToLowerInvariant();
			}
		}

		public int Id => Message.MessageId;

		public int Index => Message.MessageIndex + 1;

		public int BranchIndex => Message.SelectedBranchIndex + 1;

		public int BranchesCount => Message.AvailableBranchesCount;

		public bool? IsUserLike
		{
			get
			{
				if (Message.Message is AssistantMessage assistant)
					return assistant.IsUserLike;
				return null;
			}
		}

		public LuaChatMessageUsage? Usage => field ??= Message.Message.AdditionalData.TryGet<TokenCostViewModel>() is { } tokenCost ?
			new LuaChatMessageUsage(tokenCost) : null;

		// === Appending parts ===

		/// <summary>
		/// Appends one part described by a spec table, updating the part that already carries its key.
		/// </summary>
		/// <param name="spec">The spec table; see <c>dass.chat.append_part</c> for its fields.</param>
		/// <returns>The <c>additional_data</c> handle of the part.</returns>
		public LuaUserData AppendPart(LuaValue spec)
			=> LuaAdditionalDataAppender.AppendPart(Message.Message, spec, "chat_message:append_part(spec)");

		/// <summary>
		/// Appends one attachable handle or one custom value to the message.
		/// </summary>
		/// <param name="value">The attachable handle or value to store.</param>
		/// <param name="options">The presentation options, or <see langword="null"/> when none were passed.</param>
		/// <returns>The <c>additional_data</c> handle of the attached entry.</returns>
		public LuaUserData AppendData(LuaValue value, LuaValue options = default)
			=> LuaAdditionalDataAppender.AppendData(Message.Message, _dispatcher, value, options,
				LuaAttachmentHostKind.Message, "chat_message:append_data(handle_or_value, options)");

		/// <summary>
		/// Removes what the key names from the message.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns><see langword="true"/> when something was removed.</returns>
		public bool RemoveData(LuaValue key)
			=> LuaAttachmentListing.Remove(Message.Message, _dispatcher, key, "chat_message:remove_data(key)");

		/// <summary>
		/// Lists the entries a script may see on this message, in collection order.
		/// </summary>
		/// <returns>An array of <c>additional_data</c> handles.</returns>
		public LuaTable ListData()
		{
			var table = new LuaTable();
			var index = 1;
			foreach (var entry in LuaAttachmentListing.Collect(Message.Message))
				table.Set(index++, LuaAdditionalData.Wrap(Message.Message, entry));

			return table;
		}

		/// <summary>
		/// Looks up one entry of this message by index, replacement key or handle.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns>The <c>additional_data</c> handle, or <c>nil</c> when nothing matches.</returns>
		public LuaUserData? GetData(LuaValue key)
		{
			var entry = LuaAttachmentListing.Find(Message.Message, _dispatcher, key, "chat_message:get_data(key)");
			return entry is null ? null : LuaAdditionalData.Wrap(Message.Message, entry);
		}

		/// <summary>
		/// Checks whether this message holds an entry the key names.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns><see langword="true"/> when the entry is attached.</returns>
		public bool HasData(LuaValue key)
			=> LuaAttachmentListing.Find(Message.Message, _dispatcher, key, "chat_message:has_data(key)") is not null;

		/// <summary>
		/// Lists the tool calls the message made, in call order.
		/// </summary>
		/// <returns>An array of <c>tool_call</c> handles.</returns>
		public LuaTable ToolCalls()
		{
			var table = new LuaTable();
			var index = 1;
			foreach (var call in Message.Message.ToolCalls)
				table.Set(index++, LuaToolCall.Wrap(call, _dispatcher));

			return table;
		}
	}
}
