using System.Runtime.InteropServices;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for operating system information: <c>os.*</c>.
	/// Provides platform info, environment, and sleep.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiOs : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "os";

		/// <inheritdoc/>
		public override string Description => "Operating system details, environment variables and process control such as sleep.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.os");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.os.description");

		/// <inheritdoc/>
		public override string? Namespace => "os";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- os - extended operating system API

			Provides information about the system and basic OS operations.
			Supplements the built-in Lua os (time-related + getenv) library.

			FUNCTIONS:

			--- os.platform()
			  Returns the current platform name (note that not all platforms are supported on the dASS runtime).
			  Returns: string - "win", "linux", "freebsd", "android", "osx", "maccatalyst", "macos", "ios",
			    "tvos", "wasi", "watchos", "browser", or "unknown"

			--- os.arch()
			  Returns the processor architecture.
			  Returns: string - e.g. "x64", "arm64", "x86", "arm"

			--- os.env(name)
			  Returns the value of an environment variable, or nil if not set.
			  Parameters:
			    - name: string - environment variable name (case-insensitive on Windows)
			  Returns: string or nil

			--- os.username()
			  Returns the current user's login name.
			  Returns: string

			--- os.hostname()
			  Returns the machine's host name.
			  Returns: string

			--- os.sleep(seconds)
			  Pauses execution for the specified duration.
			  Parameters:
			    - seconds: number - duration in seconds (can be fractional, e.g. 0.5)
			  Returns: nil

			--- os.pid()
			  Returns the current process ID.
			  Returns: number

			--- os.uptime()
			  Returns the system uptime in seconds.
			  Returns: number

			EXAMPLES:

			  print("Platform:", os.platform())
			  print("Arch:", os.arch())
			  print("User:", os.username())
			  print("Host:", os.hostname())
			  print("PID:", os.pid())
			  print("Uptime:", os.uptime(), "seconds")
			  local path = os.env("PATH")
			  os.sleep(0.5) -- pause 500ms
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["platform"] = new LuaCallbackFunction(Platform);
			ns["arch"] = new LuaCallbackFunction(Arch);
			ns["env"] = new LuaCallbackFunction(Env);
			ns["getenv"] = ns["env"];
			ns["username"] = new LuaCallbackFunction(Username);
			ns["hostname"] = new LuaCallbackFunction(Hostname);
			ns["sleep"] = new LuaCallbackFunction(Sleep);
			ns["pid"] = new LuaCallbackFunction(Pid);
			ns["uptime"] = new LuaCallbackFunction(Uptime);
			return null;
		}

		private static LuaValue[] Platform(LuaCallingContext ctx, LuaValue[] args)
		{
			if (OperatingSystem.IsWindows())
				return [new LuaValue("win")];
			if (OperatingSystem.IsLinux())
				return [new LuaValue("linux")];
			if (OperatingSystem.IsFreeBSD())
				return [new LuaValue("freebsd")];
			if (OperatingSystem.IsAndroid())
				return [new LuaValue("android")];
			if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				return [new LuaValue("osx")];
			if (OperatingSystem.IsMacCatalyst())
				return [new LuaValue("maccatalyst")];
			if (OperatingSystem.IsMacOS())
				return [new LuaValue("macos")];
			if (OperatingSystem.IsIOS())
				return [new LuaValue("ios")];
			if (OperatingSystem.IsTvOS())
				return [new LuaValue("tvos")];
			if (OperatingSystem.IsWasi())
				return [new LuaValue("wasi")];
			if (OperatingSystem.IsWatchOS())
				return [new LuaValue("watchos")];
			if (OperatingSystem.IsBrowser())
				return [new LuaValue("browser")];
			return [new LuaValue("unknown")];
		}

		private static LuaValue[] Arch(LuaCallingContext ctx, LuaValue[] args)
		{
			var arch = RuntimeInformation.ProcessArchitecture switch
			{
				System.Runtime.InteropServices.Architecture.X64 => "x64",
				System.Runtime.InteropServices.Architecture.X86 => "x86",
				System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
				System.Runtime.InteropServices.Architecture.Arm => "arm",
				_ => "unknown"
			};
			return [new LuaValue(arch)];
		}

		private static LuaValue[] Env(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "os.env", "name");
			var value = Environment.GetEnvironmentVariable(args.Require<string>(0));
			if (value == null)
				return [LuaValue.Nil];
			return [new LuaValue(value)];
		}

		private static LuaValue[] Username(LuaCallingContext ctx, LuaValue[] args)
		{
			return [new LuaValue(Environment.UserName)];
		}

		private static LuaValue[] Hostname(LuaCallingContext ctx, LuaValue[] args)
		{
			return [new LuaValue(Environment.MachineName)];
		}

		private static LuaValue[] Sleep(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "os.sleep", "seconds");
			System.Threading.Thread.Sleep(TimeSpan.FromSeconds(args.Require<double>(0)));
			return [LuaValue.Nil];
		}

		private static LuaValue[] Pid(LuaCallingContext ctx, LuaValue[] args)
		{
			return [new LuaValue(Environment.ProcessId)];
		}

		private static LuaValue[] Uptime(LuaCallingContext ctx, LuaValue[] args)
		{
			return [new LuaValue(Environment.TickCount64 / 1000.0)];
		}
	}
}
