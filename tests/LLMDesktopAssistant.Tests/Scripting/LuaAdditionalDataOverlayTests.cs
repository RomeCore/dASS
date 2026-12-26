using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Additional.Chat;
using LLMDesktopAssistant.MVVM.Dynamic;
using LLMDesktopAssistant.Scripting.Lua;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// Drives the overlay-window fields of the <c>additional_data</c> handle: the window state and the
	/// <c>size_to_content()</c> call, through a real Lua state.
	/// </summary>
	public class LuaAdditionalDataOverlayTests
	{
		private static ToolCall NewHost() => new() { ToolName = "fake", ToolCallId = "call-1" };

		private static AdditionalChatDataOverlayItem NewOverlay(AdditionalChatDataOverlayState state) => new()
		{
			Content = new LuaValueAdditionalData(),
			ReplacementKey = "win",
			Title = "Win",
			Left = 0.2,
			Top = 0.3,
			Width = 0.4,
			Height = 0.5,
			State = state,
			IsTemporary = true
		};

		[Fact]
		public void Handle_ReadsAndWritesState_AndSizeToContentClearsTheSize()
		{
			var host = NewHost();
			var overlay = NewOverlay(AdditionalChatDataOverlayState.Collapsed);
			host.AddAttachment(overlay);

			var state = new LuaState();
			state.LoadDefaultLibraries();
			state.SetGlobal("item", LuaAdditionalData.Wrap(host, overlay));

			var values = state.Execute("""
				local kind, surface, st = item.kind, item.surface, item.state
				local w, h = item.width, item.height
				item.state = "hidden"
				local after = item.state
				item:size_to_content()
				local w2, h2 = item.width, item.height
				local ok = pcall(function() item.state = "bogus" end)
				return kind, surface, st, w, h, after, w2 == nil, h2 == nil, ok
				""");

			Assert.Equal("value", values[0].Str());
			Assert.Equal("overlay", values[1].Str());
			Assert.Equal("collapsed", values[2].Str());
			Assert.Equal(0.4, values[3].Number());
			Assert.Equal(0.5, values[4].Number());
			Assert.Equal("hidden", values[5].Str());
			Assert.True(values[6].Bool());
			Assert.True(values[7].Bool());
			Assert.False(values[8].Bool());

			Assert.Equal(AdditionalChatDataOverlayState.Hidden, overlay.State);
			Assert.Null(overlay.Width);
			Assert.Null(overlay.Height);
		}

		[Fact]
		public void Options_SeedTheState_AndRefuseAWrongPlacementOrName()
		{
			var options = LuaAttachmentDataOptions.Parse(new LuaTable
			{
				["surface"] = new LuaValue("overlay"),
				["state"] = new LuaValue("collapsed")
			}, "test");

			var item = Assert.IsType<AdditionalChatDataOverlayItem>(
				options.Apply(new DynamicAxamlControlAdditionalData("x", new DictionaryDynamicViewModel()),
					LuaAttachmentHostKind.Chat, "test"));
			Assert.Equal(AdditionalChatDataOverlayState.Collapsed, item.State);

			Assert.Throws<LuaRuntimeException>(() => LuaAttachmentDataOptions.Parse(new LuaTable
			{
				["surface"] = new LuaValue("tab"),
				["state"] = new LuaValue("collapsed")
			}, "test"));

			Assert.Throws<LuaRuntimeException>(() => LuaAttachmentDataOptions.Parse(new LuaTable
			{
				["surface"] = new LuaValue("overlay"),
				["state"] = new LuaValue("bogus")
			}, "test"));
		}

		[Fact]
		public void Replacement_InheritsTheStateLikeTheSize()
		{
			var previous = NewOverlay(AdditionalChatDataOverlayState.Hidden);
			var replacement = NewOverlay(AdditionalChatDataOverlayState.Normal);

			replacement.InheritFrom(previous);

			Assert.Equal(AdditionalChatDataOverlayState.Hidden, replacement.State);
			Assert.Equal(previous.Width, replacement.Width);
		}
	}
}
