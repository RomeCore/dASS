using AsyncLua;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Additional.Chat;
using LLMDesktopAssistant.MVVM.Dynamic;
using LLMDesktopAssistant.Scripting.Lua;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// Drives the <c>payload</c> property of an <c>additional_data</c> handle: the live handle behind a
	/// <c>uicontrol</c> entry and the custom value, seeded or created on read.
	/// </summary>
	public class LuaAdditionalDataPayloadTests
	{
		private static LuaState CreateState()
		{
			var state = new LuaState();
			state.LoadDefaultLibraries();
			return state;
		}

		private static ToolCall NewHost() => new() { ToolName = "fake", ToolCallId = "call-1" };

		[Fact]
		public void UicontrolPayload_IsTheHandleBehindTheEntry_EvenOnASurface()
		{
			var host = NewHost();
			var control = new LuaUiControl("old", new DictionaryDynamicViewModel());
			var additional = Assert.IsType<DynamicAxamlControlAdditionalData>(
				new LuaUiControlAttachmentHandler().TryResolve(control));
			var overlay = new AdditionalChatDataOverlayItem
			{
				Content = additional,
				ReplacementKey = "win"
			};
			host.AddAttachment(overlay);

			var state = CreateState();
			state.SetGlobal("item", LuaAdditionalData.Wrap(host, overlay));
			state.SetGlobal("ui", LuaUiControl.Wrap(control));

			var values = state.Execute("""
				local same = item.payload == ui
				local xaml = item.payload.axaml
				item.payload:set_axaml("new")
				local refused = pcall(function() item.payload = 5 end)
				return same, xaml, ui.axaml, item.payload == ui, refused
				""");

			Assert.True(values[0].Bool());
			Assert.Equal("old", values[1].Str());
			Assert.Equal("new", values[2].Str());
			Assert.Equal("new", additional.Axaml);
			Assert.True(values[3].Bool());
			Assert.False(values[4].Bool());
		}

		[Fact]
		public void UicontrolPayload_IsCreatedOnce_WhenTheEntryWasRestoredWithoutAHandle()
		{
			var host = NewHost();
			var additional = new DynamicAxamlControlAdditionalData("old", new DictionaryDynamicViewModel());
			host.AddAttachment(additional);

			var state = CreateState();
			state.SetGlobal("item", LuaAdditionalData.Wrap(host, additional));

			var values = state.Execute("""
				local first = item.payload
				local same = first == item.payload
				local xaml = first.axaml
				first.axaml = "new"
				return same, xaml, first.axaml
				""");

			Assert.True(values[0].Bool());
			Assert.Equal("old", values[1].Str());
			Assert.Equal("new", values[2].Str());
			Assert.Equal("new", additional.Axaml);
		}

		[Fact]
		public void Part_HasNoPayload_AndRefusesAWrite()
		{
			var host = NewHost();
			var state = CreateState();
			state.SetGlobal("call", LuaToolCall.Wrap(host, new LuaDataAttachmentDispatcher([])));

			var values = state.Execute("""
				local item = call:append_part{ title = "Step" }
				local nilPayload = item.payload == nil
				local refused = pcall(function() item.payload = 5 end)
				return nilPayload, refused
				""");

			Assert.True(values[0].Bool());
			Assert.False(values[1].Bool());
		}
	}
}
