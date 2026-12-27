using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Scripting.Lua;
using LLMDesktopAssistant.Tools.Execution.Domain;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// Drives the <c>tool_call</c> and <c>additional_data</c> handles through a real Lua state: the properties and
	/// methods must reach the call and its additional data exactly as the Lua contract promises.
	/// </summary>
	public class LuaToolCallHandleTests
	{
		private static LuaState CreateState()
		{
			var state = new LuaState();
			state.LoadDefaultLibraries();
			return state;
		}

		private static ToolCall NewCall() => new()
		{
			ToolName = "web-search",
			ToolCallId = "call-1",
			Arguments = "{}"
		};

		private static (LuaState State, ToolCall Call) Create(ToolStatus status = ToolStatus.Executing)
		{
			var call = NewCall();
			call.Status = status;

			var state = CreateState();
			var dispatcher = new LuaDataAttachmentDispatcher([]);
			state.SetGlobal("call", LuaToolCall.Wrap(call, dispatcher));
			return (state, call);
		}

		[Fact]
		public void Properties_ReadAndWriteTheCall()
		{
			var (state, call) = Create();

			var returned = state.Execute("""
				call.content = "hello"
				call.use_markdown = true
				call.status_icon = "Star"
				call.status_title = "Working"
				call.model_facing_notes = "note"
				call.arguments = '{"q":1}'
				call.progress = 5
				call.progress_min = 0
				call.progress_max = 10
				call.structured = { ok = true }
				return call.name, call.id, call.status, call.success, call.is_completed,
					call.content, call.arguments, call.progress, call.progress_min, call.progress_max,
					call.status_icon, call.status_title, call.structured.ok
				""");

			Assert.Equal("web-search", returned[0].Str());
			Assert.Equal("call-1", returned[1].Str());
			Assert.Equal("executing", returned[2].Str());
			returned[3].IsNilValue();
			Assert.False(returned[4].Bool());
			Assert.Equal("hello", returned[5].Str());
			Assert.Equal("{\"q\":1}", returned[6].Str());
			Assert.Equal(5, returned[7].Number());
			Assert.Equal(0, returned[8].Number());
			Assert.Equal(10, returned[9].Number());
			Assert.Equal("material:Star", returned[10].Str());
			Assert.Equal("Working", returned[11].Str());
			Assert.True(returned[12].Bool());

			Assert.Equal("hello", call.ResultContent);
			Assert.True(call.UseMarkdown);
			Assert.Equal("note", call.ModelFacingNotes);
			Assert.Equal("{\"q\":1}", call.Arguments);
			Assert.Equal(5, call.Progress);
			Assert.Equal(0, call.MinProgress);
			Assert.Equal(10, call.MaxProgress);
			Assert.NotNull(call.StructuredResult);
		}

		[Fact]
		public void Status_IsKebabCase_AndTerminalStatusGivesSuccess()
		{
			var (state, call) = Create(ToolStatus.WaitingForApproval);

			Assert.Equal("waiting-for-approval", state.Execute("return call.status").FirstValue().Str());

			call.Status = ToolStatus.Success;
			Assert.Equal("success", state.Execute("return call.status").FirstValue().Str());
			Assert.True(state.Execute("return call.success").FirstValue().Bool());
			Assert.True(state.Execute("return call.is_completed").FirstValue().Bool());

			call.Status = ToolStatus.Rejected;
			Assert.False(state.Execute("return call.success").FirstValue().Bool());
		}

		[Fact]
		public void Write_Complete_AndClear_WorkOnTheCall()
		{
			var (state, call) = Create();

			state.Execute("""
				call:write("first")
				call:write_lines({ "second", "third" })
				""");

			Assert.Equal("first" + Environment.NewLine + "second" + Environment.NewLine + "third", call.ResultContent);

			// The first verdict wins.
			state.Execute("""
				call:complete(false)
				call:complete(true)
				""");

			Assert.False(LuaScriptToolVerdict.Find(call)?.Success);
			Assert.False(state.Execute("return call.success").FirstValue().Bool());
			Assert.True(state.Execute("return call.is_completed").FirstValue().Bool());

			state.Execute("call:clear()");
			Assert.Equal(string.Empty, state.Execute("return call.content").FirstValue().Str());
		}

		[Fact]
		public void CustomData_IsStoredListedLookedUpAndRemoved()
		{
			var (state, _) = Create();

			var returned = state.Execute("""
				local item = call:append_data({ step = 3, tags = { "a", "b" } }, { replacement_key = "progress" })
				local found = call:get_data("progress")
				local listed = call:list_data()
				local equal = item == found
				local kind, visible, key = item.kind, item.visible, item.replacement_key
				local step = item.payload.step
				local tag = item.payload.tags[2]
				item.payload = { step = 4 }
				local updated = call:get_data(1).payload.step
				local removed = call:remove_data("progress")
				return kind, visible, key, step, tag, updated, equal, #listed, removed,
					call:has_data("progress"), call:get_data("progress") == nil
				""");

			Assert.Equal("value", returned[0].Str());
			Assert.False(returned[1].Bool());
			Assert.Equal("progress", returned[2].Str());
			Assert.Equal(3, returned[3].Number());
			Assert.Equal("b", returned[4].Str());
			Assert.Equal(4, returned[5].Number());
			Assert.True(returned[6].Bool());
			Assert.Equal(1, returned[7].Number());
			Assert.True(returned[8].Bool());
			Assert.False(returned[9].Bool());
			Assert.True(returned[10].Bool());
		}

		[Fact]
		public void Part_IsAppendedWithFields_AndStaleHandleRefusesWrites()
		{
			var (state, call) = Create();

			var returned = state.Execute("""
				local item = call:append_part{ title = "Step", icon = "Star", color = "#ff88cc", content = "hello" }
				local kind, title, icon, color, content = item.kind, item.title, item.icon, item.color, item.content
				item.title = "Next"
				local updated = call:get_data(1).title
				local removed = item:remove()
				local again = item:remove()
				local ok = pcall(function() item.visible = false end)
				return kind, title, icon, color, content, updated, removed, again, ok
				""");

			Assert.Equal("part", returned[0].Str());
			Assert.Equal("Step", returned[1].Str());
			Assert.Equal("material:Star", returned[2].Str());
			Assert.Equal("#ff88cc", returned[3].Str().ToLowerInvariant());
			Assert.Equal("hello", returned[4].Str());
			Assert.Equal("Next", returned[5].Str());
			Assert.True(returned[6].Bool());
			Assert.False(returned[7].Bool());
			Assert.False(returned[8].Bool());
			Assert.Empty(call.AdditionalData);
		}

		[Fact]
		public void Values_OfScalarKind_RoundTrip()
		{
			var (state, _) = Create();

			var returned = state.Execute("""
				local item = call:append_data(42)
				local value = item.payload
				local listed = call:list_data()
				return value, listed[1] == item, call:remove_data(listed[1])
				""");

			Assert.Equal(42, returned[0].Number());
			Assert.True(returned[1].Bool());
			Assert.True(returned[2].Bool());
		}
	}
}
