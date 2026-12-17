using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Scripting.Lua.API;

namespace LLMDesktopAssistant.Tests.Scripting
{
	public class LuaApiArgsTests
	{
		private sealed class Handle
		{
		}

		[Fact]
		public void Require_ReadsRequestedTypes()
		{
			var args = new LuaApiArgs(
				[new LuaValue(42.0), new LuaValue("text"), LuaValue.True],
				"dass.test.call", "number", "text", "flag");

			Assert.Equal(42, args.Require<int>(0));
			Assert.Equal("text", args.Require<string>(1));
			Assert.True(args.Require<bool>(2));
		}

		[Fact]
		public void Require_NumericString_ReadsAsNumber()
		{
			var args = new LuaApiArgs([new LuaValue("0x10")], "dass.test.call", "count");

			Assert.Equal(16, args.Require<int>(0));
		}

		[Fact]
		public void Require_NumberDoesNotBecomeString()
		{
			var args = new LuaApiArgs([new LuaValue(42.0)], "dass.test.call", "title");

			var ex = Assert.Throws<LuaRuntimeException>(() => args.Require<string>(0));
			Assert.Equal("dass.test.call: argument 1 (title) must be a string, got number.", ex.Message);
		}

		[Fact]
		public void Require_FractionalInteger_Fails()
		{
			var args = new LuaApiArgs([new LuaValue(2.5)], "dass.test.call", "count");

			var ex = Assert.Throws<LuaRuntimeException>(() => args.Require<int>(0));
			Assert.Equal("dass.test.call: argument 1 (count) must be an integer, got number.", ex.Message);
		}

		[Fact]
		public void Require_MissingArgument_TrimsOptionalNameInMessage()
		{
			var args = new LuaApiArgs([], "dass.toast.info", "title", "[description]");

			var ex = Assert.Throws<LuaRuntimeException>(() => args.Require<string>(1));
			Assert.Equal("dass.toast.info: argument 2 (description) must be a string, got nil.", ex.Message);
		}

		[Fact]
		public void Require_IndexBeyondParameters_OmitsName()
		{
			var args = new LuaApiArgs([], "dass.test.call", "first");

			var ex = Assert.Throws<LuaRuntimeException>(() => args.Require<string>(2));
			Assert.Equal("dass.test.call: argument 3 must be a string, got nil.", ex.Message);
		}

		[Fact]
		public void Require_UserData_ReturnsWrappedTarget()
		{
			var handle = new Handle();
			var args = new LuaApiArgs([new LuaValue(new LuaUserData(handle))], "dass.test.call", "target");

			Assert.Same(handle, args.Require<Handle>(0));
		}

		[Fact]
		public void Optional_AbsentAndNil_ReturnNull()
		{
			var args = new LuaApiArgs([LuaValue.Nil], "dass.test.call", "[first]", "[second]");

			Assert.Null(args.Optional<string>(0));
			Assert.Null(args.Optional<string>(1));
			Assert.Null(args.Optional<int>(1));
		}

		[Fact]
		public void Optional_WrongType_ThrowsWithOrNilMessage()
		{
			var args = new LuaApiArgs([new LuaValue(5.0)], "dass.test.call", "title");

			var ex = Assert.Throws<LuaRuntimeException>(() => args.Optional<string>(0));
			Assert.Equal("dass.test.call: argument 1 (title) must be a string or nil, got number.", ex.Message);
		}

		[Fact]
		public void Has_ReportsPresentNonNilArguments()
		{
			var args = new LuaApiArgs([LuaValue.Nil, new LuaValue("x")], "dass.test.call");

			Assert.False(args.Has(0));
			Assert.True(args.Has(1));
			Assert.False(args.Has(2));
			Assert.Equal(2, args.Count);
			Assert.Equal(LuaType.Nil, args[5].Type);
		}

		[Fact]
		public void RequireOptions_UsesParameterNameAsPath()
		{
			var table = new LuaTable { ["content"] = new LuaValue("hi") };
			var args = new LuaApiArgs(
				[new LuaValue("message"), new LuaValue(table)],
				"dass.chat.append_part", "message", "options");

			var options = args.RequireOptions(1);

			Assert.Equal("options", options.Path);
			Assert.Equal("hi", options.Require<string>("content"));
		}

		[Fact]
		public void OptionalOptions_Absent_ReturnsNull()
		{
			var args = new LuaApiArgs([new LuaValue("message")], "dass.chat.append_part", "message", "[options]");

			Assert.Null(args.OptionalOptions(1));
		}

		[Fact]
		public void RequireOptions_NotATable_ThrowsWithArgumentName()
		{
			var args = new LuaApiArgs([new LuaValue("message"), new LuaValue("nope")], "dass.chat.append_part", "message", "options");

			var ex = Assert.Throws<LuaRuntimeException>(() => args.RequireOptions(1));
			Assert.Equal("dass.chat.append_part: argument 2 (options) must be a table, got string.", ex.Message);
		}

		[Fact]
		public void Options_MatchesKeysIgnoringCaseAndSeparators()
		{
			var table = new LuaTable
			{
				["hook_type"] = new LuaValue("tool"),
				["Hook Target"] = new LuaValue("fs-read")
			};
			var options = new LuaApiOptions("dass.hook.register", table, "options");

			Assert.True(options.Has("hookType"));
			Assert.Equal("tool", options.Require<string>("hook-type"));
			Assert.Equal("fs-read", options.Require<string>("hookTarget"));
		}

		[Fact]
		public void Options_RequireMissing_NamesOptionPath()
		{
			var options = new LuaApiOptions("dass.chat.append_part", new LuaTable(), "options");

			var ex = Assert.Throws<LuaRuntimeException>(() => options.Require<string>("content"));
			Assert.Equal("dass.chat.append_part: options.content must be a string, got nil.", ex.Message);
		}

		[Fact]
		public void Options_OptionalWrongType_ThrowsWithOrNilMessage()
		{
			var table = new LuaTable { ["content"] = new LuaValue(5.0) };
			var options = new LuaApiOptions("dass.chat.append_part", table, "options");

			var ex = Assert.Throws<LuaRuntimeException>(() => options.Optional<string>("content"));
			Assert.Equal("dass.chat.append_part: options.content must be a string or nil, got number.", ex.Message);
		}

		[Fact]
		public void Options_NestedTable_ExtendsPathAndFailsDeep()
		{
			var nested = new LuaTable { ["flag"] = new LuaValue("not-a-bool") };
			var table = new LuaTable { ["sub_opts"] = new LuaValue(nested) };
			var options = new LuaApiOptions("dass.test.call", table, "options");

			var sub = options.RequireOptions("sub_opts");
			Assert.Equal("options.sub_opts", sub.Path);

			var ex = Assert.Throws<LuaRuntimeException>(() => sub.Require<bool>("flag"));
			Assert.Equal("dass.test.call: options.sub_opts.flag must be a boolean, got string.", ex.Message);
		}

		[Fact]
		public void Options_OptionalNested_AbsentReturnsNull()
		{
			var options = new LuaApiOptions("dass.test.call", new LuaTable(), "options");

			Assert.Null(options.OptionalOptions("sub_opts"));
		}

		[Fact]
		public void Error_PrefixesCallAndOptionsPath()
		{
			var args = new LuaApiArgs([], "dass.web.request", "url");
			var options = new LuaApiOptions("dass.web.request", new LuaTable(), "options.sub_opts");

			Assert.Equal("dass.web.request: no transport", args.Error("no transport").Message);
			Assert.Equal("dass.web.request: options.sub_opts: bad flag", options.Error("bad flag").Message);
		}
	}
}
