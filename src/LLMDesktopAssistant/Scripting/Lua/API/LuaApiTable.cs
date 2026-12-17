using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API with extended table utilities: <c>table.*</c>.
	/// Supplements the built-in table library with commonly needed functions.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiTable : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "table";

		/// <inheritdoc/>
		public override string Description => "Table helpers beyond the built-in library: array checks, search, map/filter/reduce, slicing, keys and values, merging, cloning and iteration.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.table");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.table.description");

		/// <inheritdoc />
		public override string? Namespace => "table";

		/// <inheritdoc />
		public override string? Manuals => """
			--- table - extended table utilities

			Supplements the built-in Lua table library.

			FUNCTIONS:
			
			--- table.empty_array()
			  Creates an empty array table. This table will be encoded as an array in JSON
			  or other structured formats, instead of an objects.
			  Returns: table

			--- table.is_array(t)
			  Checks if a table is an array (i.e., has sequential numeric indices starting from 1 without string keys).
			  Also accepts empty tables serialized from JSON (see json.* and rpc.* namespaces) or created from table.empty_array().
			  Returns: boolean
			
			--- table.contains(t, value)
			  Checks if a value exists in the table (shallow comparison).
			  Parameters:
			    - t: table - table to search
			    - value: any - value to find
			  Returns: boolean

			--- table.find(t, value)
			  Returns the first key/index where the value is found, or nil.
			  Parameters:
			    - t: table - table to search
			    - value: any - value to find
			  Returns: key or nil

			--- table.map(t, func)
			  Returns a new table where each element is transformed by func(value, key).
			  Parameters:
			    - t: table - source table
			    - func: function(value, key) -> new_value
			  Returns: table

			--- table.filter(t, func)
			  Returns a new table with elements where func(value, key) returns true.
			  Parameters:
			    - t: table - source table
			    - func: function(value, key) -> boolean
			  Returns: table

			--- table.reduce(t, func, initial)
			  Reduces the table to a single value using a binary function.
			  Parameters:
			    - t: table - source table
			    - func: function(accumulator, value, key) -> new_accumulator
			    - initial: any - initial accumulator value
			  Returns: any - final accumulator

			--- table.slice(t, start, [end])
			  Returns a slice of the array (1-based inclusive).
			  Parameters:
			    - t: table - array table
			    - start: number - start index (1-based)
			    - end: number (optional) - end index (inclusive), default: #t
			  Returns: table - new array

			--- table.keys(t)
			  Returns an array of all keys in the table.
			  Parameters:
			    - t: table - source table
			  Returns: table - array of keys

			--- table.values(t)
			  Returns an array of all values in the table.
			  Parameters:
			    - t: table - source table
			  Returns: table - array of values

			--- table.merge(t1, t2)
			  Merges t2 into t1. For arrays, appends elements.
			  For objects, overwrites/replaces keys from t2.
			  Parameters:
			    - t1: table - target table
			    - t2: table - source table
			  Returns: new merged table

			--- table.clone(t)
			  Returns a shallow copy of the table.
			  Parameters:
			    - t: table - source table
			  Returns: table - copy
			
			--- table.deep_clone(t)
			  Returns a deep copy of the table.
			  Parameters:
			    - t: table - source table
			  Returns: table - copy
			
			--- table.is_empty(t)
			  Returns true if the table has no elements (array part and hash part).
			  Parameters:
			    - t: table - source table
			  Returns: boolean

			--- table.size(t)
			  Returns the total number of elements in the table (all keys).
			  Parameters:
			    - t: table - source table
			  Returns: number

			--- table.first(t)
			--- table.last(t)
			  Returns the first/last element of an array table, or nil if empty.
			  Parameters:
			    - t: table - array table
			  Returns: element or nil

			--- table.each(t, func)
			  Iterates over all elements, calling func(value, key) for each.
			  Parameters:
			    - t: table - source table
			    - func: function(value, key)
			  Returns: nil
			
			--- table.times(element, count)
			  Creates a new array table by repeating the given element `count` times.
			  Parameters:
			    - element: any - the value to repeat
			    - count: number - number of repetitions (must be >= 0)
			  Returns: table - array with `count` copies of `element`
			  Example: table.times("hello", 3) -> {"hello", "hello", "hello"}
			
			EXAMPLES:

			  local t = {1, 2, 3, 4, 5}
			  print(table.contains(t, 3)) -- true
			  print(table.find(t, 4))     -- 4
			  local doubled = table.map(t, function(v) return v * 2 end)
			  local evens = table.filter(t, function(v) return v % 2 == 0 end)
			  local sum = table.reduce(t, function(a, v) return a + v end, 0)
			  local head = table.slice(t, 1, 3) -- {1, 2, 3}
			  print(table.first(t)) -- 1
			  print(table.last(t))  -- 5
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["empty_array"] = new LuaCallbackFunction(EmptyArray);
			ns["is_array"] = new LuaCallbackFunction(IsArray);
			ns["contains"] = new LuaCallbackFunction(Contains);
			ns["find"] = new LuaCallbackFunction(Find);
			ns["map"] = new LuaCallbackFunction(Map);
			ns["filter"] = new LuaCallbackFunction(Filter);
			ns["reduce"] = new LuaCallbackFunction(Reduce);
			ns["slice"] = new LuaCallbackFunction(Slice);
			ns["keys"] = new LuaCallbackFunction(Keys);
			ns["values"] = new LuaCallbackFunction(Values);
			// TODO: table.merge runs through DeepMergeWith, which overwrites array elements by index
			// instead of appending them, while the manual promises "For arrays, appends elements"
			// and says nothing about the deep merge. Decide the semantics here or fix the manual.
			ns["merge"] = new LuaCallbackFunction(Merge);
			ns["clone"] = new LuaCallbackFunction(Clone);
			ns["deep_clone"] = new LuaCallbackFunction(DeepClone);
			ns["is_empty"] = new LuaCallbackFunction(IsEmpty);
			ns["size"] = new LuaCallbackFunction(Size);
			ns["first"] = new LuaCallbackFunction(First);
			ns["last"] = new LuaCallbackFunction(Last);
			ns["each"] = new LuaCallbackFunction(Each);
			ns["times"] = new LuaCallbackFunction(Times);
			return null;
		}

		private static LuaValue[] EmptyArray(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return [LuaExtensions.CreateArrayTable()];
		}

		private static LuaValue[] IsArray(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.is_array", "t");
			return [LuaValue.FromBoolean(LuaExtensions.IsArrayTable(args.Require<LuaTable>(0)))];
		}

		private static LuaValue[] Contains(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.contains", "t", "value");
			var t = args.Require<LuaTable>(0);
			var value = args[1];

			foreach (var kv in t.Entries)
			{
				if (ValuesEqual(kv.Value, value))
					return [LuaValue.True];
			}
			return [LuaValue.False];
		}

		private static LuaValue[] Find(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.find", "t", "value");
			var t = args.Require<LuaTable>(0);
			var value = args[1];

			foreach (var kv in t.Entries)
			{
				if (ValuesEqual(kv.Value, value))
					return [kv.Key];
			}
			return [LuaValue.Nil];
		}

		private static LuaValue[] Map(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.map", "t", "func");
			var t = args.Require<LuaTable>(0);
			var func = ReadFunction(args, 1);

			var result = new LuaTable();
			foreach (var kv in t.Entries)
			{
				var newVal = func.Invoke(ctx, kv.Value, kv.Key);
				result.Set(kv.Key, newVal.Length > 0 ? newVal[0] : LuaValue.Nil);
			}
			return [result];
		}

		private static LuaValue[] Filter(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.filter", "t", "func");
			var t = args.Require<LuaTable>(0);
			var func = ReadFunction(args, 1);

			var isArray = IsArray(t);
			var result = new LuaTable();

			if (isArray)
			{
				int idx = 1;
				for (int i = 1; i <= t.Length; i++)
				{
					var val = t.Get(i);
					var keep = func.Invoke(ctx, val, new LuaValue((double)i));
					if (keep.Length > 0 && keep[0].Type == LuaType.Boolean && keep[0].AsBooleanUnsafe())
					{
						result[idx] = val;
						idx++;
					}
				}
			}
			else
			{
				foreach (var kv in t.Entries)
				{
					var keep = func.Invoke(ctx, kv.Value, kv.Key);
					if (keep.Length > 0 && keep[0].Type == LuaType.Boolean && keep[0].AsBooleanUnsafe())
						result.Set(kv.Key, kv.Value);
				}
			}

			return [result];
		}

		private static bool IsArray(LuaTable t)
		{
			int len = t.Length;
			if (len == 0)
			{
				foreach (var _ in t.Entries)
					return false;
				return true;
			}
			for (int i = 1; i <= len; i++)
			{
				if (t.Get(i).IsNil)
					return false;
			}
			foreach (var kv in t.Entries)
			{
				if (kv.Key.Type != LuaType.Number)
					return false;
			}
			return true;
		}

		private static LuaValue[] Reduce(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.reduce", "t", "func", "initial");
			var t = args.Require<LuaTable>(0);
			var func = ReadFunction(args, 1);
			var acc = args[2];

			foreach (var kv in t.Entries)
			{
				var result = func.Invoke(ctx, acc, kv.Value, kv.Key);
				acc = result.Length > 0 ? result[0] : LuaValue.Nil;
			}
			return [acc];
		}

		private static LuaValue[] Slice(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.slice", "t", "start", "[end]");
			var t = args.Require<LuaTable>(0);
			int start = (int)args.Require<double>(1);

			int len = t.Length;
			int end = (int)args.Optional(2, (double)len);

			if (start < 1) start = 1;
			if (end > len) end = len;

			var result = new LuaTable();
			if (start > end)
				return [result];

			int idx = 1;
			for (int i = start; i <= end; i++)
			{
				result[idx] = t.Get(i);
				idx++;
			}
			return [result];
		}

		private static LuaValue[] Keys(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.keys", "t");
			var t = args.Require<LuaTable>(0);

			var result = new LuaTable();
			int idx = 1;
			foreach (var kv in t.Entries)
			{
				result[idx] = kv.Key;
				idx++;
			}
			return [result];
		}

		private static LuaValue[] Values(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.values", "t");
			var t = args.Require<LuaTable>(0);

			var result = new LuaTable();
			int idx = 1;
			foreach (var kv in t.Entries)
			{
				result[idx] = kv.Value;
				idx++;
			}
			return [result];
		}

		private static LuaValue[] Merge(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.merge", "t1", "t2");
			var t1 = args.Require<LuaTable>(0);
			var t2 = args.Require<LuaTable>(1);

			return [t1.DeepMergeWith(t2)];
		}

		private static LuaValue[] Clone(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.clone", "t");
			return [args.Require<LuaTable>(0).ShallowClone()];
		}

		private static LuaValue[] DeepClone(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.deep_clone", "t");
			return [args.Require<LuaTable>(0).DeepClone()];
		}

		private static LuaValue[] IsEmpty(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.is_empty", "t");
			var t = args.Require<LuaTable>(0);

			foreach (var _ in t.Entries)
				return [LuaValue.False];
			return [LuaValue.True];
		}

		private static LuaValue[] Size(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.size", "t");
			var t = args.Require<LuaTable>(0);

			int count = 0;
			foreach (var _ in t.Entries)
				count++;
			return [new LuaValue(count)];
		}

		private static LuaValue[] First(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.first", "t");
			var t = args.Require<LuaTable>(0);
			if (t.Length == 0)
				return [LuaValue.Nil];
			return [t.Get(1)];
		}

		private static LuaValue[] Last(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.last", "t");
			var t = args.Require<LuaTable>(0);
			int len = t.Length;
			if (len == 0)
				return [LuaValue.Nil];
			return [t.Get(len)];
		}

		private static LuaValue[] Each(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.each", "t", "func");
			var t = args.Require<LuaTable>(0);
			var func = ReadFunction(args, 1);

			foreach (var kv in t.Entries)
				func.Invoke(ctx, kv.Value, kv.Key);
			return [LuaValue.Nil];
		}

		private static LuaValue[] Times(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "table.repeat", "element", "count");
			int count = (int)args.Require<double>(1);
			if (count < 0)
				throw args.Error("argument 2 (count) must be >= 0.");

			var element = args[0];
			var result = new LuaTable();
			for (int i = 1; i <= count; i++)
				result[i] = element;
			return [result];
		}

		// --- Helper ---

		private static LuaFunction ReadFunction(LuaApiArgs args, int index)
		{
			if (args[index].Type != LuaType.Function)
				throw args.Error($"argument {index + 1} (func) must be a function.");

			return args[index].AsFunctionUnsafe();
		}

		private static bool ValuesEqual(LuaValue a, LuaValue b)
		{
			if (a.IsNil)
				return b.IsNil;

			if (a.Type != b.Type)
				return false;

			return a.Type switch
			{
				LuaType.Boolean => a.AsBooleanUnsafe() == b.AsBooleanUnsafe(),
				LuaType.Number => a.AsNumberUnsafe() == b.AsNumberUnsafe(),
				LuaType.String => a.AsStringUnsafe() == b.AsStringUnsafe(),
				_ => a.Equals(b),
			};
		}
	}
}
