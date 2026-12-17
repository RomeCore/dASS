using AsyncLua;
using AsyncLua.Values;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Reads the positional arguments of a Lua API callback as typed CLR values and reports mismatches against
	/// the function's parameter list.
	/// </summary>
	/// <remarks>
	/// A missing argument is <c>nil</c>, matching Lua: an absent slot and an explicit nil fail the same checks.
	/// Parameter names are supplied once at construction (<c>"title"</c>, <c>"[description]"</c>) and the
	/// square brackets are trimmed only when an error message is built.
	/// </remarks>
	public readonly struct LuaApiArgs
	{
		private readonly LuaValue[] _values;
		private readonly string _call;
		private readonly string[] _parameters;

		/// <summary>
		/// Creates a reader over the raw callback arguments.
		/// </summary>
		/// <param name="values">The arguments passed by the Lua script.</param>
		/// <param name="call">The dotted function name used as the error message prefix, e.g. <c>dass.toast.info</c>.</param>
		/// <param name="parameters">The parameter names in positional order; a bracketed name like <c>[description]</c> marks an optional parameter.</param>
		public LuaApiArgs(LuaValue[] values, string call, params string[] parameters)
		{
			_values = values ?? [];
			_call = call;
			_parameters = parameters ?? [];
		}

		/// <summary>
		/// The dotted function name used as the prefix of every error message.
		/// </summary>
		public string Call => _call;

		/// <summary>
		/// The number of arguments the Lua script passed.
		/// </summary>
		public int Count => _values.Length;

		/// <summary>
		/// The raw arguments, for variadic functions that have to walk the whole list.
		/// </summary>
		public LuaValue[] Values => _values;

		/// <summary>
		/// Gets the argument at <paramref name="index"/>, or <c>nil</c> when the script passed fewer arguments.
		/// </summary>
		public LuaValue this[int index] => index >= 0 && index < _values.Length ? _values[index] : LuaValue.Nil;

		/// <summary>
		/// Whether the script passed a non-nil value at <paramref name="index"/>.
		/// </summary>
		public bool Has(int index) => !this[index].IsNil;

		/// <summary>
		/// Reads the required argument at <paramref name="index"/> as <typeparamref name="T"/>.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The argument is absent, nil or cannot be read as <typeparamref name="T"/>.</exception>
		public T Require<T>(int index)
		{
			var value = this[index];
			if (value.TryRead<T>(out var result))
				return result;

			throw Error($"argument {index + 1}{ParameterSuffix(index)} must be {DescribeType(typeof(T))}, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the optional value type argument at <paramref name="index"/> as <typeparamref name="T"/>, or
		/// returns <see langword="null"/> when the argument is absent or nil.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The argument is present and cannot be read as <typeparamref name="T"/>.</exception>
		public T? Optional<T>(int index) where T : struct
		{
			var value = this[index];
			if (value.IsNil)
				return null;

			if (value.TryRead(out T result))
				return result;

			throw Error($"argument {index + 1}{ParameterSuffix(index)} must be {DescribeType(typeof(T))} or nil, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the optional reference type argument at <paramref name="index"/> as <typeparamref name="T"/>, or
		/// returns <see langword="null"/> when the argument is absent or nil.
		/// </summary>
		/// <remarks>
		/// The trailing parameter exists only to give this overload a distinct signature: C# does not overload
		/// generic methods by constraints, so the value type variant alone would not compile.
		/// </remarks>
		/// <exception cref="LuaRuntimeException">The argument is present and cannot be read as <typeparamref name="T"/>.</exception>
		public T? Optional<T>(int index, bool _ = false) where T : class
		{
			var value = this[index];
			if (value.IsNil)
				return null;

			if (value.TryRead(out T result))
				return result;

			throw Error($"argument {index + 1}{ParameterSuffix(index)} must be {DescribeType(typeof(T))} or nil, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the argument at <paramref name="index"/> as <typeparamref name="T"/>, or returns
		/// <paramref name="fallback"/> when the argument is absent or nil.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The argument is present and cannot be read as <typeparamref name="T"/>.</exception>
		public T Optional<T>(int index, T fallback)
		{
			var value = this[index];
			if (value.IsNil)
				return fallback;

			if (value.TryRead(out T result))
				return result;

			throw Error($"argument {index + 1}{ParameterSuffix(index)} must be {DescribeType(typeof(T))} or nil, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the required options table at <paramref name="index"/>.
		/// </summary>
		/// <remarks>
		/// The options path is taken from the parameter name at that index, or <c>options</c> when the name is
		/// missing or blank.
		/// </remarks>
		/// <exception cref="LuaRuntimeException">The argument is absent, nil or not a table.</exception>
		public LuaApiOptions RequireOptions(int index)
		{
			var table = Require<LuaTable>(index);
			return new LuaApiOptions(_call, table, OptionsPath(index));
		}

		/// <summary>
		/// Reads the optional options table at <paramref name="index"/>, or returns <see langword="null"/> when
		/// the argument is absent or nil.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The argument is present and not a table.</exception>
		public LuaApiOptions? OptionalOptions(int index)
		{
			var table = Optional<LuaTable>(index);
			return table is null ? null : new LuaApiOptions(_call, table, OptionsPath(index));
		}

		/// <summary>
		/// Builds a runtime exception prefixed with the Lua function name.
		/// </summary>
		public LuaRuntimeException Error(string message) => new($"{_call}: {message}");

		/// <summary>
		/// Builds the human-readable expected-type phrase used in conversion errors.
		/// </summary>
		internal static string DescribeType(Type type)
		{
			if (Nullable.GetUnderlyingType(type) is { } underlying)
				type = underlying;

			if (type == typeof(string))
				return "a string";
			if (type == typeof(bool))
				return "a boolean";
			if (IsIntegerType(type))
				return "an integer";
			if (type == typeof(double) || type == typeof(float) || type == typeof(decimal))
				return "a number";
			if (type == typeof(LuaTable))
				return "a table";
			if (type == typeof(LuaFunction))
				return "a function";
			if (type == typeof(LuaUserData))
				return "userdata";
			if (type == typeof(LuaThread))
				return "a thread";
			if (type == typeof(LuaValue))
				return "a Lua value";
			if (type == typeof(object))
				return "a value";

			return $"a {type.Name}";
		}

		private string OptionsPath(int index)
		{
			var name = ParameterName(index);
			return name.Length == 0 ? "options" : name;
		}

		private string ParameterSuffix(int index)
		{
			var name = ParameterName(index);
			return name.Length == 0 ? string.Empty : $" ({name})";
		}

		private string ParameterName(int index)
		{
			if (index < 0 || index >= _parameters.Length)
				return string.Empty;

			var name = _parameters[index].AsSpan().Trim();
			if (name.Length >= 2 && name[0] == '[' && name[^1] == ']')
				name = name[1..^1].Trim();

			return name.ToString();
		}

		private static bool IsIntegerType(Type type)
		{
			return type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort) ||
				type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);
		}
	}
}
