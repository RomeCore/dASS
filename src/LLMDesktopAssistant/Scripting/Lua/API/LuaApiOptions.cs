using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Reads the fields of a Lua options table by key and reports errors against the option's dotted path.
	/// </summary>
	/// <remarks>
	/// Keys are matched through <see cref="IdentifierIgnoreCaseComparer.Instance"/>, so <c>hook_type</c>,
	/// <c>hookType</c> and <c>hook-type</c> name the same option. A nested table is read with
	/// <see cref="RequireOptions(string)"/> or <see cref="OptionalOptions(string)"/>, which extend the path
	/// (<c>options.sub_opts</c>) so a deep error names the exact field.
	/// </remarks>
	public readonly struct LuaApiOptions
	{
		private readonly LuaTable _table;
		private readonly string _call;
		private readonly string _path;
		private readonly Dictionary<string, LuaValue> _values;

		/// <summary>
		/// Creates a reader over an options table.
		/// </summary>
		/// <param name="call">The dotted function name used as the error message prefix.</param>
		/// <param name="table">The options table.</param>
		/// <param name="path">The dotted path of the table, e.g. <c>options</c> or <c>options.sub_opts</c>.</param>
		public LuaApiOptions(string call, LuaTable table, string path)
		{
			ArgumentNullException.ThrowIfNull(table);

			_table = table;
			_call = call;
			_path = path;

			var values = new Dictionary<string, LuaValue>(IdentifierIgnoreCaseComparer.Instance);
			foreach (var entry in table.Entries)
				if (entry.Key.Type == LuaType.String)
					values[entry.Key.AsString()] = entry.Value;

			_values = values;
		}

		/// <summary>
		/// The dotted function name used as the prefix of every error message.
		/// </summary>
		public string Call => _call;

		/// <summary>
		/// The dotted path of this table, which prefixes every option name in error messages.
		/// </summary>
		public string Path => _path;

		/// <summary>
		/// The raw options table, for functions that have to pass it on or walk it whole.
		/// </summary>
		public LuaTable Table => _table;

		/// <summary>
		/// Whether the table holds a non-nil value under <paramref name="key"/>.
		/// </summary>
		public bool Has(string key) => _values.TryGetValue(key, out var value) && !value.IsNil;

		/// <summary>
		/// Looks up the raw value under <paramref name="key"/>.
		/// </summary>
		public bool TryGet(string key, out LuaValue value) => _values.TryGetValue(key, out value);

		/// <summary>
		/// Gets the raw value under <paramref name="key"/>, or <c>nil</c> when the key is absent.
		/// </summary>
		public LuaValue Get(string key) => _values.TryGetValue(key, out var value) ? value : LuaValue.Nil;

		/// <summary>
		/// Reads the required option <paramref name="key"/> as <typeparamref name="T"/>.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The key is absent, nil or cannot be read as <typeparamref name="T"/>.</exception>
		public T Require<T>(string key)
		{
			var value = Get(key);
			if (value.TryRead<T>(out var result))
				return result;

			throw FieldError(key, $"must be {LuaApiArgs.DescribeType(typeof(T))}, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the optional value type option <paramref name="key"/> as <typeparamref name="T"/>, or returns
		/// <see langword="null"/> when the key is absent or its value is nil.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The key is present and cannot be read as <typeparamref name="T"/>.</exception>
		public T? Optional<T>(string key) where T : struct
		{
			var value = Get(key);
			if (value.IsNil)
				return null;

			if (value.TryRead(out T result))
				return result;

			throw FieldError(key, $"must be {LuaApiArgs.DescribeType(typeof(T))} or nil, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the optional reference type option <paramref name="key"/> as <typeparamref name="T"/>, or returns
		/// <see langword="null"/> when the key is absent or its value is nil.
		/// </summary>
		/// <remarks>
		/// The trailing parameter exists only to give this overload a distinct signature: C# does not overload
		/// generic methods by constraints, so the value type variant alone would not compile.
		/// </remarks>
		/// <exception cref="LuaRuntimeException">The key is present and cannot be read as <typeparamref name="T"/>.</exception>
		public T? Optional<T>(string key, bool _ = false) where T : class
		{
			var value = Get(key);
			if (value.IsNil)
				return null;

			if (value.TryRead(out T result))
				return result;

			throw FieldError(key, $"must be {LuaApiArgs.DescribeType(typeof(T))} or nil, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the option <paramref name="key"/> as <typeparamref name="T"/>, or returns
		/// <paramref name="fallback"/> when the key is absent or its value is nil.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The key is present and cannot be read as <typeparamref name="T"/>.</exception>
		public T Optional<T>(string key, T fallback)
		{
			var value = Get(key);
			if (value.IsNil)
				return fallback;

			if (value.TryRead(out T result))
				return result;

			throw FieldError(key, $"must be {LuaApiArgs.DescribeType(typeof(T))} or nil, got {value.TypeName}.");
		}

		/// <summary>
		/// Reads the nested options table under <paramref name="key"/>.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The key is absent, nil or not a table.</exception>
		public LuaApiOptions RequireOptions(string key)
		{
			var table = Require<LuaTable>(key);
			return new LuaApiOptions(_call, table, $"{_path}.{key}");
		}

		/// <summary>
		/// Reads the nested options table under <paramref name="key"/>, or returns <see langword="null"/> when
		/// the key is absent or its value is nil.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The key is present and not a table.</exception>
		public LuaApiOptions? OptionalOptions(string key)
		{
			var table = Optional<LuaTable>(key);
			return table is null ? null : new LuaApiOptions(_call, table, $"{_path}.{key}");
		}

		/// <summary>
		/// Builds a runtime exception prefixed with the function name and the options path.
		/// </summary>
		public LuaRuntimeException Error(string message) => new($"{_call}: {_path}: {message}");

		private LuaRuntimeException FieldError(string key, string message)
			=> new($"{_call}: {_path}.{key} {message}");
	}
}
