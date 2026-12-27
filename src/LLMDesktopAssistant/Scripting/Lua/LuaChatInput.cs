using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// A live handle over one chat input buffer, exposed to Lua as the <c>chat_input</c> userdata.
	/// </summary>
	/// <remarks>
	/// The handle never stores the resolved state: <see cref="GetUserInput"/> answers with the buffer the handle
	/// stands for, so the active handle (<see cref="LuaChatInputActive"/>) follows the input on every call while a
	/// fixed handle always stays on the draft or the edit buffer it was created for.
	/// </remarks>
	public class LuaChatInput
	{
		private readonly Chat _chat;
		private readonly LuaDataAttachmentDispatcher _dispatcher;
		private readonly UserInputState? _state;

		/// <summary>
		/// Initializes a fixed handle over one input state.
		/// </summary>
		/// <param name="chat">The chat that owns the state.</param>
		/// <param name="state">The buffer the handle stands for.</param>
		/// <param name="dispatcher">The dispatcher that resolves attachable handles.</param>
		protected LuaChatInput(Chat chat, UserInputState state, LuaDataAttachmentDispatcher dispatcher)
		{
			_chat = chat;
			_state = state;
			_dispatcher = dispatcher;
		}

		/// <summary>
		/// Initializes a handle whose buffer is resolved by <see cref="GetUserInput"/> on every call.
		/// </summary>
		/// <param name="chat">The chat that owns the input.</param>
		/// <param name="dispatcher">The dispatcher that resolves attachable handles.</param>
		protected LuaChatInput(Chat chat, LuaDataAttachmentDispatcher dispatcher)
		{
			_chat = chat;
			_dispatcher = dispatcher;
		}

		/// <summary>
		/// Gets the chat that owns the input.
		/// </summary>
		protected Chat Chat => _chat;

		/// <summary>
		/// Gets the dispatcher that resolves attachable handles.
		/// </summary>
		protected LuaDataAttachmentDispatcher Dispatcher => _dispatcher;

		/// <summary>
		/// Wraps one fixed input buffer into a <c>chat_input</c> userdata.
		/// </summary>
		/// <param name="chat">The chat that owns the state.</param>
		/// <param name="state">The buffer the handle stands for.</param>
		/// <param name="dispatcher">The dispatcher that resolves attachable handles.</param>
		/// <returns>The userdata wrapping the handle.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(Chat chat, UserInputState state, LuaDataAttachmentDispatcher dispatcher)
			=> new(new LuaChatInput(chat, state, dispatcher), "chat_input")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaChatInput))
			};

		/// <summary>
		/// Resolves the input state this handle works with.
		/// </summary>
		/// <returns>The fixed state the handle wraps, or the chat's active state for the active handle.</returns>
		[LuaHidden]
		public virtual UserInputState GetUserInput()
			=> _state ?? throw new InvalidOperationException("The chat input handle has no fixed state.");

		/// <summary>
		/// Gets or sets the text of the input buffer.
		/// </summary>
		public string Content
		{
			get => GetUserInput().Content;
			set => GetUserInput().Content = value ?? string.Empty;
		}

		/// <summary>
		/// Appends one part described by a spec table, updating the part that already carries its key.
		/// </summary>
		/// <param name="spec">The spec table; see <c>dass.chat.append_part</c> for its fields.</param>
		/// <returns>The <c>additional_data</c> handle of the part.</returns>
		public LuaUserData AppendPart(LuaValue spec)
		{
			var state = GetUserInput();
			return LuaAdditionalDataAppender.AppendPart(state, spec, "chat_input:append_part(spec)");
		}

		/// <summary>
		/// Appends one custom value to the input buffer.
		/// </summary>
		/// <param name="value">The custom value to store.</param>
		/// <param name="options">The options table, or <see langword="null"/> when none were passed.</param>
		/// <returns>The <c>additional_data</c> handle of the stored entry.</returns>
		public LuaUserData AppendData(LuaValue value, LuaValue options = default)
		{
			var state = GetUserInput();
			return LuaAdditionalDataAppender.AppendData(state, _dispatcher, value, options,
				LuaAttachmentHostKind.Input, "chat_input:append_data(value, options)");
		}

		/// <summary>
		/// Removes what the key names from the input buffer.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns><see langword="true"/> when something was removed.</returns>
		public bool RemoveData(LuaValue key)
		{
			var state = GetUserInput();
			return LuaAttachmentListing.Remove(state, _dispatcher, key, "chat_input:remove_data(key)");
		}

		/// <summary>
		/// Lists the entries attached to the input buffer, in collection order.
		/// </summary>
		/// <returns>An array of <c>additional_data</c> handles.</returns>
		public LuaTable ListData()
		{
			var state = GetUserInput();
			var table = new LuaTable();
			var index = 1;
			foreach (var entry in LuaAttachmentListing.Collect(state))
				table.Set(index++, LuaAdditionalData.Wrap(state, entry));

			return table;
		}

		/// <summary>
		/// Looks up one entry of the input buffer by index, replacement key or handle.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns>The <c>additional_data</c> handle, or <c>nil</c> when nothing matches.</returns>
		public LuaUserData? GetData(LuaValue key)
		{
			var state = GetUserInput();
			var entry = LuaAttachmentListing.Find(state, _dispatcher, key, "chat_input:get_data(key)");
			return entry is null ? null : LuaAdditionalData.Wrap(state, entry);
		}

		/// <summary>
		/// Checks whether the input buffer holds an entry the key names.
		/// </summary>
		/// <param name="key">A 1-based index, a replacement key, an <c>additional_data</c> handle or an attachable handle.</param>
		/// <returns><see langword="true"/> when the entry is attached.</returns>
		public bool HasData(LuaValue key)
		{
			var state = GetUserInput();
			return LuaAttachmentListing.Find(state, _dispatcher, key, "chat_input:has_data(key)") is not null;
		}

		/// <summary>
		/// Determines whether two handles refer to the same input buffer.
		/// </summary>
		/// <param name="other">The other operand of the comparison.</param>
		/// <returns><see langword="true"/> when both handles stand for the same buffer of the same chat.</returns>
		[LuaMetamethod("__eq")]
		public bool IsSameInput(object? other)
		{
			if (other is not LuaChatInput handle || !ReferenceEquals(_chat, handle._chat))
				return false;

			if ((this is LuaChatInputActive) != (handle is LuaChatInputActive))
				return false;

			return ReferenceEquals(GetUserInput(), handle.GetUserInput());
		}

		/// <summary>
		/// Describes the handle for <c>tostring()</c>.
		/// </summary>
		/// <returns>The short description, e.g. <c>chat_input[draft]</c>.</returns>
		[LuaMetamethod("__tostring")]
		public virtual string Describe()
			=> ReferenceEquals(GetUserInput(), _chat.EditUserInputState) ? "chat_input[edit]" : "chat_input[draft]";
	}
}
