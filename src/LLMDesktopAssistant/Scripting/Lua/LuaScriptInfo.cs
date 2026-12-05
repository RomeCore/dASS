using System.Collections.Immutable;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	public class LuaScriptInfo : AddonChangedBase<LuaScriptInfo, LuaScriptChange>
	{
		/// <summary>
		/// The namespace for the Lua script. Used for registering functions and variables via '_NS' table.
		/// If <see langword="null"/>, no namespace is used. If empty, the global namespace is used.
		/// </summary>
		public string? Namespace
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The human and agent-readable manuals to put in the <see cref="Namespace"/> table and associated with this script.
		/// Will take no effect if <see cref="Namespace"/> is <see langword="null"/>.
		/// </summary>
		public string? Manuals
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Whether the script is a native script, meaning it is not provided by script file.
		/// </summary>
		public bool IsNative
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The scripts and namespaces this script needs loaded before it runs. An entry is a script key, or
		/// <c>ns$namespace</c> for every script publishing into that exact namespace.
		/// </summary>
		public ImmutableList<string> Dependencies
		{
			get;
			set => SetProperty(ref field, value);
		} = [];

		/// <summary>
		/// The scripts and namespaces that should be loaded before this script when they exist, but whose absence
		/// does not block it.
		/// </summary>
		public ImmutableList<string> OptionalDependencies
		{
			get;
			set => SetProperty(ref field, value);
		} = [];

		/// <summary>
		/// Runs the script body and returns the handlers that undo it, or <see langword="null"/> when the body
		/// registered nothing the platform has to undo.
		/// </summary>
		public Func<LuaTable, LuaTable?, LuaService, LuaScriptCleanup?> Loader
		{
			get;
			set => SetProperty(ref field, value);
		} = (_, _, _) => null;
	}
}
