using AsyncLua;
using AsyncLua.Values;

namespace LLMDesktopAssistant.Tests
{
	/// <summary>
	/// Assertion helpers that unwrap the tagged <see cref="LuaValue"/> struct for tests.
	/// </summary>
	internal static class TestLuaExtensions
	{
		/// <summary>
		/// Asserts the value is a Lua number and returns its payload.
		/// </summary>
		public static double Number(this LuaValue value)
		{
			Assert.Equal(LuaType.Number, value.Type);
			return value.AsNumber();
		}

		/// <summary>
		/// Asserts the value is a Lua string and returns its payload.
		/// </summary>
		public static string Str(this LuaValue value)
		{
			Assert.Equal(LuaType.String, value.Type);
			return value.AsString();
		}

		/// <summary>
		/// Asserts the value is a Lua boolean and returns its payload.
		/// </summary>
		public static bool Bool(this LuaValue value)
		{
			Assert.Equal(LuaType.Boolean, value.Type);
			return value.AsBoolean();
		}

		/// <summary>
		/// Asserts the value is a Lua table and returns its payload.
		/// </summary>
		public static LuaTable Table(this LuaValue value)
		{
			Assert.Equal(LuaType.Table, value.Type);
			return value.AsTable();
		}

		/// <summary>
		/// Asserts the value is a Lua function and returns its payload.
		/// </summary>
		public static LuaFunction Function(this LuaValue value)
		{
			Assert.Equal(LuaType.Function, value.Type);
			return value.AsFunction();
		}

		/// <summary>
		/// Asserts the value is Lua userdata and returns its payload.
		/// </summary>
		public static LuaUserData UserData(this LuaValue value)
		{
			Assert.Equal(LuaType.UserData, value.Type);
			return value.AsUserData();
		}

		/// <summary>
		/// Asserts the value is Lua userdata and returns its wrapped target.
		/// </summary>
		public static object Unwrapped(this LuaValue value)
			=> value.UserData().Target;

		/// <summary>
		/// Asserts the value is nil.
		/// </summary>
		public static void IsNilValue(this LuaValue value)
			=> Assert.Equal(LuaType.Nil, value.Type);

		/// <summary>
		/// Returns the first return value of a chunk, or nil when the chunk returned nothing.
		/// </summary>
		public static LuaValue FirstValue(this LuaValue[] values)
			=> values.Length > 0 ? values[0] : LuaValue.Nil;
	}
}
