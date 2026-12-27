using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The active chat input handle exposed to Lua as the <c>chat_input_active</c> userdata returned by
	/// <c>dass.chat.input()</c>.
	/// </summary>
	/// <remarks>
	/// Every property and method of the inherited <see cref="LuaChatInput"/> resolves the buffer on the spot, so the
	/// handle follows the input while the user enters or leaves edit mode. The <see cref="Draft"/> and
	/// <see cref="Edit"/> properties hand out fixed handles for explicit access to either buffer.
	/// </remarks>
	public sealed class LuaChatInputActive : LuaChatInput
	{
		/// <summary>
		/// Initializes the active input handle over a chat.
		/// </summary>
		/// <param name="chat">The chat whose active input state the handle follows.</param>
		/// <param name="dispatcher">The dispatcher that resolves attachable handles.</param>
		public LuaChatInputActive(Chat chat, LuaDataAttachmentDispatcher dispatcher)
			: base(chat, dispatcher)
		{
		}

		/// <summary>
		/// Wraps the chat's active input into a <c>chat_input_active</c> userdata.
		/// </summary>
		/// <param name="chat">The chat whose active input state the handle follows.</param>
		/// <param name="dispatcher">The dispatcher that resolves attachable handles.</param>
		/// <returns>The userdata wrapping the handle.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(Chat chat, LuaDataAttachmentDispatcher dispatcher)
			=> new(new LuaChatInputActive(chat, dispatcher), "chat_input_active")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaChatInputActive))
			};

		/// <inheritdoc/>
		[LuaHidden]
		public override UserInputState GetUserInput() => Chat.ActiveUserInputState;

		/// <summary>
		/// Gets a fixed handle over the new-message draft.
		/// </summary>
		public LuaUserData Draft => Wrap(Chat, Chat.UserInputState, Dispatcher);

		/// <summary>
		/// Gets a fixed handle over the edit buffer, or <c>nil</c> when no message is being edited.
		/// </summary>
		public LuaUserData? Edit => Chat.FindEditMessage() is null
			? null
			: Wrap(Chat, Chat.EditUserInputState, Dispatcher);

		/// <summary>
		/// Gets a value indicating whether a message is currently being edited.
		/// </summary>
		public bool IsEditing => Chat.FindEditMessage() is not null;

		/// <summary>
		/// Gets the message being edited, or <c>nil</c> when no message is being edited.
		/// </summary>
		public LuaUserData? EditingMessage => Chat.FindEditMessage() is { } message
			? LuaChatMessage.Wrap(message, Dispatcher)
			: null;

		/// <summary>
		/// Describes the handle for <c>tostring()</c>.
		/// </summary>
		/// <returns>The short description, e.g. <c>chat_input_active[draft]</c>.</returns>
		[LuaMetamethod("__tostring")]
		public override string Describe() => IsEditing ? "chat_input_active[edit]" : "chat_input_active[draft]";
	}
}
