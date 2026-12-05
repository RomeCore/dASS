using AsyncLua.Values;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// One namespace of the Lua state: the empty table scripts see, the values it serves, and who put each value there.
	/// </summary>
	/// <remarks>
	/// The table is only the face - it carries the metatable and stays empty of values, which is what makes
	/// <c>__newindex</c> fire on every assignment. Values live in <see cref="Store"/> and are read back through
	/// <c>__index</c>, so a script that publishes a key is recorded in <see cref="Owners"/> and that key can never be
	/// replaced by anybody else.
	/// </remarks>
	public sealed class LuaNamespace(string name, LuaTable table, LuaNamespace? parent)
	{
		/// <summary>
		/// The owner key of a value the platform itself put in the namespace, such as a child namespace table.
		/// </summary>
		public const string PlatformOwner = "%platform";

		/// <summary>
		/// Gets the dotted path of the namespace, or an empty string for the global table.
		/// </summary>
		public string Name { get; } = name;

		/// <summary>
		/// Gets the name to show in a message or a log line, which spells the global table as <c>_G</c>.
		/// </summary>
		public string DisplayName => Name.Length == 0 ? LuaVariables.GlobalTable : Name;

		/// <summary>
		/// Gets the table the scripts see. It carries the metatable and no values of its own.
		/// </summary>
		public LuaTable Table { get; } = table;

		/// <summary>
		/// Gets the table the values actually live in.
		/// </summary>
		public LuaTable Store { get; } = new();

		/// <summary>
		/// Gets the namespace this one hangs off, or <see langword="null"/> for the global table.
		/// </summary>
		public LuaNamespace? Parent { get; } = parent;

		/// <summary>
		/// Gets the child namespaces by their last path segment, keyed by the name they are reachable as.
		/// </summary>
		public Dictionary<string, LuaNamespace> Children { get; } = new(StringComparer.Ordinal);

		/// <summary>
		/// Gets the owner of every published value, keyed by the value's name.
		/// </summary>
		public Dictionary<string, string> Owners { get; } = new(StringComparer.Ordinal);

		/// <summary>
		/// Gets the manuals of the scripts that currently publish into this namespace, in load order.
		/// </summary>
		public List<Manual> Manuals { get; } = [];

		/// <summary>
		/// Reads a value published into this namespace, or <c>nil</c> when nobody published it.
		/// </summary>
		public LuaValue Get(string key) => Store.Get(key);

		/// <summary>
		/// Renders a Lua key as the name a namespace uses for it.
		/// </summary>
		public static string KeyText(LuaValue key) => key is LuaString text ? text.Value : key.ToString();

		/// <summary>
		/// Captures the keys the face table holds right now, for the before/after diff of one load.
		/// </summary>
		public HashSet<string> SnapshotKeys()
		{
			var keys = new HashSet<string>(StringComparer.Ordinal);
			foreach (var entry in Table.Entries)
				keys.Add(KeyText(entry.Key));
			return keys;
		}

		/// <summary>
		/// Stores a value without touching its owner, for the platform's own bookkeeping.
		/// </summary>
		public void Publish(string key, LuaValue value, string owner)
		{
			Store.Set(key, value);
			Owners[key] = owner;
		}

		/// <summary>
		/// Removes one published value, whoever owns it, for the platform's own bookkeeping.
		/// </summary>
		public void Withdraw(string key)
		{
			Store.Set(key, LuaNil.Instance);
			Owners.Remove(key);
		}

		/// <summary>
		/// Forgets every value the specified owner published and reports the keys that went away.
		/// </summary>
		public List<string> Revoke(string owner)
		{
			var removed = new List<string>();
			foreach (var (key, keyOwner) in Owners.ToList())
			{
				if (!string.Equals(keyOwner, owner, StringComparison.Ordinal))
					continue;
				Store.Set(key, LuaNil.Instance);
				Owners.Remove(key);
				removed.Add(key);
			}

			Manuals.RemoveAll(manual => string.Equals(manual.Owner, owner, StringComparison.Ordinal));
			return removed;
		}

		/// <summary>
		/// The manuals of one publishing script.
		/// </summary>
		public readonly record struct Manual(string Owner, string Text);
	}
}
