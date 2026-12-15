using System.Collections.Immutable;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The load state of one Lua script inside the Lua environment of one chat.
	/// </summary>
	public enum LuaScriptLoadState
	{
		/// <summary>
		/// The script is in the effective set, but no load pass has looked at it yet.
		/// </summary>
		Unknown,

		/// <summary>
		/// The script is applied to the Lua state.
		/// </summary>
		Loaded,

		/// <summary>
		/// The script is not loaded because one of its hard dependencies cannot be resolved.
		/// </summary>
		Blocked,

		/// <summary>
		/// The script body threw while loading and was rolled back.
		/// </summary>
		Failed
	}

	/// <summary>
	/// Why a hard dependency of a script cannot be resolved.
	/// </summary>
	public enum LuaScriptBlockedReason
	{
		/// <summary>
		/// No addon matches the declared entry.
		/// </summary>
		Missing,

		/// <summary>
		/// The dependency exists but has a fatal diagnostic and never reaches the effective set.
		/// </summary>
		Invalid,

		/// <summary>
		/// The dependency exists and is valid, but it is switched off in this chat.
		/// </summary>
		Disabled,

		/// <summary>
		/// The dependency exists, but none of its versions satisfies the declared restrictions.
		/// </summary>
		VersionMismatch
	}

	/// <summary>
	/// The outcome of the last load attempt of one script, as the Lua world of one chat sees it.
	/// </summary>
	/// <remarks>
	/// The status is a snapshot value: the tree replaces the whole map after a pass, so a reader never sees a
	/// half-updated entry. A failure keeps strings instead of the exception object, because the map lives as long
	/// as the chat and an exception drags its stack and closures along.
	/// </remarks>
	public sealed record LuaScriptLoadStatus
	{
		/// <summary>
		/// The key of the script this status belongs to.
		/// </summary>
		public required string ScriptKey { get; init; }

		/// <summary>
		/// The load state of the script.
		/// </summary>
		public required LuaScriptLoadState State { get; init; }

		/// <summary>
		/// Whether the script is a native API host rather than a file addon.
		/// </summary>
		public bool IsNative { get; init; }

		/// <summary>
		/// The dependency entry as the script declared it: a key, a name, an alias or <c>ns$namespace</c>.
		/// </summary>
		public string? DependencyEntry { get; init; }

		/// <summary>
		/// Why <see cref="DependencyEntry"/> cannot be resolved.
		/// </summary>
		public LuaScriptBlockedReason? BlockedReason { get; init; }

		/// <summary>
		/// The blocked scripts between this one and the unresolved entry, outermost first.
		/// </summary>
		public ImmutableList<string> DependencyChain { get; init; } = [];

		/// <summary>
		/// The type name of the exception that aborted the load.
		/// </summary>
		public string? ExceptionType { get; init; }

		/// <summary>
		/// The message of the exception that aborted the load.
		/// </summary>
		public string? ExceptionMessage { get; init; }

		/// <summary>
		/// The stack trace of the exception that aborted the load.
		/// </summary>
		public string? StackTrace { get; init; }

		/// <summary>
		/// When the last load attempt started.
		/// </summary>
		public DateTimeOffset? LastAttempt { get; init; }

		/// <summary>
		/// Gets a value indicating whether the script needs the attention of the user.
		/// </summary>
		public bool IsProblem => State is LuaScriptLoadState.Blocked or LuaScriptLoadState.Failed;

		/// <summary>
		/// Creates the status of a script no load pass has looked at yet.
		/// </summary>
		public static LuaScriptLoadStatus Unknown(string scriptKey, bool isNative) => new()
		{
			ScriptKey = scriptKey,
			State = LuaScriptLoadState.Unknown,
			IsNative = isNative
		};

		/// <summary>
		/// Creates the status of a script that is applied to the Lua state.
		/// </summary>
		public static LuaScriptLoadStatus Loaded(string scriptKey, bool isNative) => new()
		{
			ScriptKey = scriptKey,
			State = LuaScriptLoadState.Loaded,
			IsNative = isNative
		};

		/// <summary>
		/// Creates the status of a script that is not loaded because a dependency is unavailable.
		/// </summary>
		public static LuaScriptLoadStatus Blocked(string scriptKey, bool isNative, string dependencyEntry,
			LuaScriptBlockedReason reason, ImmutableList<string> dependencyChain) => new()
		{
			ScriptKey = scriptKey,
			State = LuaScriptLoadState.Blocked,
			IsNative = isNative,
			DependencyEntry = dependencyEntry,
			BlockedReason = reason,
			DependencyChain = dependencyChain
		};

		/// <summary>
		/// Creates the status of a script whose body threw while loading.
		/// </summary>
		public static LuaScriptLoadStatus Failed(string scriptKey, bool isNative, Exception exception,
			DateTimeOffset lastAttempt) => new()
		{
			ScriptKey = scriptKey,
			State = LuaScriptLoadState.Failed,
			IsNative = isNative,
			ExceptionType = exception.GetType().Name,
			ExceptionMessage = exception.Message,
			StackTrace = exception.StackTrace,
			LastAttempt = lastAttempt
		};
	}
}
