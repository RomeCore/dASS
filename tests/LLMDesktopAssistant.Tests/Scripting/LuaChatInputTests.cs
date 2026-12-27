using AsyncLua;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.MVVM.Dynamic;
using LLMDesktopAssistant.Scripting.Lua;
using LLMDesktopAssistant.Tests.Fakes;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// Drives the <c>chat_input</c> and <c>chat_input_active</c> handles through a real Lua state: the active
	/// handle follows the edit mode, while draft/edit handles stay on their own buffer.
	/// </summary>
	public class LuaChatInputTests
	{
		private static (Chat Chat, LuaState State) Create()
		{
			var chat = new Chat(new EmptyServiceProvider());
			var state = new LuaState();
			state.LoadDefaultLibraries();
			var dispatcher = new LuaDataAttachmentDispatcher([]);
			state.SetGlobal("input", LuaChatInputActive.Wrap(chat, dispatcher));
			return (chat, state);
		}

		[Fact]
		public void ActiveHandle_ReadsAndWritesTheDraft_AndExposesItsData()
		{
			var (chat, state) = Create();

			var values = state.Execute("""
				input.content = "draft text"
				local item = input:append_part{ title = "Step", replacement_key = "k" }
				local value = input:append_data({ step = 1 })
				local listed = input:list_data()
				local found = input:get_data("k")
				return input.content, item.kind, value.kind, value.payload.step, #listed, found == item,
					input:has_data("k"), input.draft:has_data("k"), input.draft == input.draft,
					input ~= input.draft, input.get_user_input == nil, tostring(input), tostring(input.draft)
				""");

			Assert.Equal("draft text", values[0].Str());
			Assert.Equal("part", values[1].Str());
			Assert.Equal("value", values[2].Str());
			Assert.Equal(1, values[3].Number());
			Assert.Equal(2, values[4].Number());
			Assert.True(values[5].Bool());
			Assert.True(values[6].Bool());
			Assert.True(values[7].Bool());
			Assert.True(values[8].Bool());
			Assert.True(values[9].Bool());
			Assert.True(values[10].Bool());
			Assert.Equal("chat_input_active[draft]", values[11].Str());
			Assert.Equal("chat_input[draft]", values[12].Str());
			Assert.Equal("draft text", chat.UserInputState.Content);
			Assert.Equal(2, chat.UserInputState.AdditionalData.Count);
		}

		[Fact]
		public void ActiveHandle_FollowsEditMode_WhileFixedHandlesStayOnTheirBuffers()
		{
			var (chat, state) = Create();
			chat.UserInputState.Content = "draft text";

			var message = new UserMessage
			{
				Content = "original",
				SenderLogin = "tester",
				Visibility = MessageVisibility.Always,
				VisibleTo = [],
				IsVisibleToWhiteList = false
			};
			var branched = new BranchedMessage
			{
				Message = message,
				MessageId = 7,
				MessageIndex = 0
			};
			chat.Messages.Add(branched);
			chat.BeginEdit(branched);

			var values = state.Execute("""
				local editBefore = input.edit
				local editHandleSame = editBefore == input.edit
				local activeIsFixed = input == input.draft
				local before = { input.is_editing, input.editing_message ~= nil, input.content,
					editBefore.content, input.draft.content }
				input.content = "edited"
				input:append_part{ title = "edit part", replacement_key = "e" }
				input.draft:append_part{ title = "draft part", replacement_key = "d" }
				return before[1], before[2], before[3], before[4], before[5],
					editHandleSame, activeIsFixed,
					input.content, editBefore.content, input.draft.content,
					input.edit:has_data("e"), input.draft:has_data("d"),
					#input:list_data(), #input.draft:list_data()
				""");

			Assert.True(values[0].Bool());
			Assert.True(values[1].Bool());
			Assert.Equal("original", values[2].Str());
			Assert.Equal("original", values[3].Str());
			Assert.Equal("draft text", values[4].Str());
			Assert.True(values[5].Bool());
			Assert.False(values[6].Bool());
			Assert.Equal("edited", values[7].Str());
			Assert.Equal("edited", values[8].Str());
			Assert.Equal("draft text", values[9].Str());
			Assert.True(values[10].Bool());
			Assert.True(values[11].Bool());
			Assert.Equal(1, values[12].Number());
			Assert.Equal(1, values[13].Number());

			chat.EndEdit();

			var after = state.Execute("""
				return input.is_editing, input.edit == nil, input.content,
					tostring(input), input == input.draft
				""");

			Assert.False(after[0].Bool());
			Assert.True(after[1].Bool());
			Assert.Equal("draft text", after[2].Str());
			Assert.Equal("chat_input_active[draft]", after[3].Str());
			Assert.False(after[4].Bool());
		}

		[Fact]
		public void Input_RefusesAttachableHandlesAndSurfaces()
		{
			var (_, state) = Create();
			state.SetGlobal("ui", LuaUiControl.Wrap(new LuaUiControl("xaml", new DictionaryDynamicViewModel())));

			var values = state.Execute("""
				local handleRefused = pcall(function() input:append_data(ui) end)
				local surfaceRefused = pcall(function() input:append_data({ x = 1 }, { surface = "rail" }) end)
				return handleRefused, surfaceRefused
				""");

			Assert.False(values[0].Bool());
			Assert.False(values[1].Bool());
		}
	}
}
