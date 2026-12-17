using System.Globalization;
using System.Runtime.CompilerServices;
using AsyncLua;
using AsyncLua.Values;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Scripting.Lua;
using RCParsing.Utils;
using Serilog;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace LLMDesktopAssistant.MVVM.Dynamic
{
	/// <summary>
	/// A dynamic view model over a Lua table. String keys become members, the array part is exposed
	/// through the indexer and the <see cref="StructuredDynamicViewModel.Items"/> view, and Lua
	/// functions become asynchronous commands.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The input table is the single source of truth: the view model reads and writes it directly.
	/// On construction two helper functions are injected into the table:
	/// <c>data:set(name, value)</c> writes a value (and fires <c>__changed</c>) and
	/// <c>data:notify(name)</c> re-raises a change for a value the script modified itself.
	/// </para>
	/// <para>
	/// Reactivity towards Lua is driven by the optional <c>__changed(self, name, old, new)</c>
	/// function stored in the table. It is invoked (via the captured <see cref="LuaCallingContext"/>)
	/// whenever the view model itself writes a value, but never for <c>notify</c>.
	/// </para>
	/// <para>
	/// Lua functions exposed as commands are invoked with method semantics: the table itself is
	/// passed as <c>self</c> (matching colon-call syntax), followed by the command parameter when
	/// one is supplied. A function is thus expected to be declared like <c>function(self, ...)</c>.
	/// </para>
	/// </remarks>
	public class LuaValueDynamicViewModel : StructuredDynamicViewModel
	{
		/// <summary>The name of the Lua callback invoked when a value is changed by the view model.</summary>
		public const string ChangedKey = "__changed";

		/// <summary>The name of the helper function injected into the table to write a value.</summary>
		public const string SetKey = "set";

		/// <summary>The name of the helper function injected into the table to re-raise a change.</summary>
		public const string NotifyKey = "notify";

		private static readonly IReadOnlySet<string> ServiceKeys =
			new HashSet<string>(StringComparer.Ordinal) { ChangedKey, SetKey, NotifyKey };

		private readonly ConditionalWeakTable<LuaFunction, IAsyncRelayCommand<object?>> _commandCache = new();

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaValueDynamicViewModel"/> class.
		/// </summary>
		/// <param name="data">The Lua table exposed as a view model.</param>
		/// <param name="context">The calling context used to invoke Lua callbacks and commands.</param>
		public LuaValueDynamicViewModel(LuaTable data, LuaCallingContext context)
		{
			Data = data ?? throw new ArgumentNullException(nameof(data));
			Context = context ?? throw new ArgumentNullException(nameof(context));
			InjectHelpers();
		}

		/// <summary>Gets the underlying Lua table.</summary>
		public LuaTable Data { get; }

		/// <summary>Gets the calling context used to invoke Lua callbacks.</summary>
		public LuaCallingContext Context { get; }

		/// <inheritdoc/>
		protected override IReadOnlySet<string> HiddenKeys => ServiceKeys;

		/// <inheritdoc/>
		protected override IEnumerable<string> EnumerateDataKeys()
		{
			foreach (var key in Data.Keys)
			{
				if (key.Type != LuaType.String)
					continue;

				var text = key.AsStringUnsafe();
				if (!ServiceKeys.Contains(text))
					yield return text;
			}
		}

		/// <inheritdoc/>
		protected override int CountEntries()
		{
			// TODO: Count currently reports the total number of data entries (service keys excluded).
			// Perhaps it should report the array length instead? Revisit once real usage shows up.
			var count = Data.Count;
			foreach (var hidden in ServiceKeys)
			{
				if (Data.ContainsKey(new LuaValue(hidden)))
					count--;
			}

			return count;
		}

		/// <inheritdoc/>
		protected override bool TryGetRawValue(string key, out object? raw)
		{
			var value = TryParseIndex(key, out var index) ? Data.Get(index + 1) : Data.Get(key);
			if (value.IsNil)
			{
				raw = null;
				return false;
			}

			raw = value;
			return true;
		}

		/// <inheritdoc/>
		protected override void SetRawValue(string key, object? raw)
		{
			var value = raw is LuaValue lua ? lua : LuaValue.Nil;
			if (TryParseIndex(key, out var index))
				Data.Set(index + 1, value);
			else
				Data.Set(key, value);
		}

		/// <inheritdoc/>
		protected override object? RawToClr(Or<int, string> key, object? raw)
		{
			if (raw is not LuaValue value)
				return raw;

			return value.Type switch
			{
				LuaType.Nil => null,
				LuaType.Table => new LuaValueDynamicViewModel(value.AsTableUnsafe(), Context),
				LuaType.Function => _commandCache.GetValue(value.AsFunctionUnsafe(), CreateCommand),
				LuaType.UserData when value.AsUserDataUnsafe().Target is LuaImage image => LuaImageBitmap.FromImage(image),
				_ => value.ToClrObject<object>()
			};
		}

		/// <inheritdoc/>
		protected override object? ClrToRaw(string key, object? value)
		{
			return LuaValueConverter.ToLuaValue(value);
		}

		/// <inheritdoc/>
		protected override bool RawEquals(object? left, object? right)
		{
			if (left is null)
				return right is null || right is LuaValue rightValue && rightValue.IsNil;
			if (right is null)
				return left is LuaValue leftValue && leftValue.IsNil;
			return Equals(left, right);
		}

		/// <inheritdoc/>
		protected override bool TryGetArrayRawItem(int index, out object? raw)
		{
			if (index < 0 || index >= Data.Length)
			{
				raw = null;
				return false;
			}

			var value = Data.Get(index + 1);
			if (value.IsNil)
			{
				raw = null;
				return false;
			}

			raw = value;
			return true;
		}

		/// <inheritdoc/>
		protected override int GetArrayLength() => Data.Length;

		/// <inheritdoc/>
		protected override void OnMemberWritten(string key, object? oldRaw, object? newRaw)
		{
			var handler = Data.Get(ChangedKey);
			if (handler.Type != LuaType.Function)
				return;

			_ = InvokeChangedAsync(
				handler.AsFunctionUnsafe(),
				KeyToLua(key),
				oldRaw is LuaValue oldValue ? oldValue : LuaValue.Nil,
				newRaw is LuaValue newValue ? newValue : LuaValue.Nil);
		}

		private void InjectHelpers()
		{
			// A non-empty array table must stay one: adding the helper keys flips `is_array` to false, so a
			// snapshot would save the list as a dictionary with "1", "2" keys - and a bound ItemsControl
			// would come back empty after a reload, silently. Array members need no helper anyway.
			if (Data.Length > 0 && Data.IsArrayTable())
				return;

			Data.Set(SetKey, new LuaCallbackFunction((_, args) =>
			{
				if (args.Length >= 3)
					SetDynamicMember(NameToKey(args[1]), args[2]);
				return [];
			}, SetKey));

			Data.Set(NotifyKey, new LuaCallbackFunction((_, args) =>
			{
				if (args.Length >= 2)
					NotifyMemberChanged(NameToKey(args[1]));
				return [];
			}, NotifyKey));
		}

		private IAsyncRelayCommand<object?> CreateCommand(LuaFunction function)
		{
			return new AsyncRelayCommand<object?>(async parameter =>
			{
				try
				{
					// Method semantics: pass the owner table as `self`, then the command parameter when present.
					var args = parameter is null
						? new LuaValue[] { Data }
						: new LuaValue[] { Data, LuaValueConverter.ToLuaValue(parameter) };
					await function.InvokeAsync(Context, args).ConfigureAwait(false);
				}
				catch (Exception ex)
				{
					Log.Error(ex, "Lua command '{Name}' failed", function);
				}
			});
		}

		private async Task InvokeChangedAsync(LuaFunction function, LuaValue name, LuaValue oldValue, LuaValue newValue)
		{
			try
			{
				await function.InvokeAsync(Context, Data, name, oldValue, newValue).ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				Log.Error(ex, "Lua '__changed' callback failed");
			}
		}

		private static bool TryParseIndex(string key, out int index)
		{
			return int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index);
		}

		private static string NameToKey(LuaValue name)
		{
			switch (name.Type)
			{
				case LuaType.String:
					return name.AsStringUnsafe();
				case LuaType.Number:
					var number = name.AsNumberUnsafe();
					return number >= 1 && number == Math.Truncate(number)
						? ((int)number - 1).ToString(CultureInfo.InvariantCulture)
						: name.ToString();
				default:
					return name.ToString();
			}
		}

		private static LuaValue KeyToLua(string key)
		{
			return TryParseIndex(key, out var index)
				? new LuaValue(index + 1)
				: new LuaValue(key);
		}
	}
}
