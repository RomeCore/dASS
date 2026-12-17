using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Loading;
using LLMDesktopAssistant.Addons.Management;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;
using LLMDesktopAssistant.Utils.Files;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for reloading addons from inside a running script - <c>dass.addon.*</c>.
	/// </summary>
	/// <remarks>
	/// A file tool only marks the addon managers invalid: the chat reloads them at the tool-batch barrier, so a
	/// script that writes an addon file and reads it back in the same run still sees the old copy. This API reloads
	/// on the spot. Runtime sources are the exception - a hook registered with <c>dass.hook.register</c> is live the
	/// moment the call returns and needs no reload.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiAddons(
		IAddonManagerInvalidator invalidator,
		IAddonPathImpactDetector impactDetector,
		IEnumerable<IAddonTypeDescriptor> typeDescriptors) : LuaApiBase
	{
		private readonly List<(AddonKind Kind, string Name)> _kindNames = BuildKindNames(typeDescriptors);
		private readonly Dictionary<string, AddonKind> _kindByName = BuildKindByName(typeDescriptors);

		/// <inheritdoc/>
		public override string Name => "dass-addon";

		/// <inheritdoc/>
		public override string Description => "Reloads and inspects addon kinds (skills, tools, agents, packs) from inside a running script.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-addon");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-addon.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.addon";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- dass.addon - reloading addons from inside a script

			A file tool only marks the addon managers invalid: the chat reloads them when the running tool batch
			ends, so a script that writes 'packs/my_pack/skills/x/SKILL.md' and then reads it back in the same run still
			sees the old copy. `dass.addon.reload` reloads now, inside the run.

			Runtime sources are different. For example, a hook registered with `dass.hook.register` is live the moment the call
			returns, and removing it takes effect as immediately, so runtime addons never need a reload.

			FUNCTIONS:

			--- dass.addon.reload([target]) -> table
			  Reloads the addon managers addressed by the target and reports what was reloaded.

			  Parameters:
			    - target: nil, string or table (optional)
			        nil - every addon kind, pack folders rescanned
			        string - a path: the kinds are detected from it exactly as a file tool detects them
			          (operation "edit", file or directory unknown)
			        table - options:
			            all: boolean (default false) - every addon kind, pack folders rescanned
			            pack: boolean (default false) - rescan the pack folders of the chat and the application,
			              so packs that appeared, disappeared or were renamed are picked up
			            path: string - detect the kinds from this path
			            operation: string (default "edit") - "create", "edit" or "delete", used by the detection
			            is_file: boolean - whether the path is a file; omitted means unknown, so both
			              interpretations are applied
			            kinds: array of strings - explicit addon type names, for example { "skills", "tools" }
			          All of them combine: every part adds to the set that is reloaded.

			  Returns: table with
			    - kinds: array of strings - the addon type names that were reloaded
			    - reloaded: boolean - false when nothing matched, so no manager was touched
			    - reason: string or nil - why nothing matched

			  The valid type names are the addon type descriptors of this build: skills, agents, tools,
			  templates, context, commands, hooks, scripts/lua, plus "pack" and "all". A singular form is
			  accepted too ("skill", "tool"), and the match ignores case.

			--- dass.addon.detect_kinds(path, [operation], [is_file]) -> array of strings
			  Detects which addon kinds a path would reload, without reloading anything.

			  Parameters:
			    - path: string - the touched path; relative paths resolve against the chat's working directory
			    - operation: string (optional, default "edit") - "create", "edit" or "delete"
			    - is_file: boolean (optional) - whether the path is a file; omitted means unknown

			  Returns: array of strings - the detected type names, empty when the path is outside every addon
			  folder of this chat.

			NOTES:

			  - Reloading parses the addon files, so call it once after the last write of a batch, not after every
			    file: ten calls to reload are ten parses of the same packs.
			  - A path outside every addon folder is not an error: `reloaded` is false and `reason` says why.
			  - Reloading "scripts/lua" while a script runs re-reads the script files but does not re-run the
			    running state: the refresh takes a non-blocking lock and a busy state is left alone. Write the new
			    script, reload, and call into it from a later run.
			  - The change is announced to the agent as an addon delta in the next prompt, so a skill, sub-agent,
			    tool or memory block that appeared or disappeared is visible without a new chat.
			  - This does not touch the state of the calling script: only the addon managers recollect their
			    addons.
			  - Use reloading only if your script uses just created addons (e.g. call a 'my-tool' tool after just created
			    'my-tool.lua' file), if not, dass.addon.reload is REDUNDANT, because addons are ALWAYS reloaded after
			    script execution (lua-execute, shell-* tools and scripted tools), so no reload is needed.

			EXAMPLES:

			  -- A tool that writes its own skill and wants to use it in this run
			  fs.write(".agents/skills/mine/SKILL.md", body)
			  local report = dass.addon.reload(".agents/skills/mine/SKILL.md")
			  if not report.reloaded then print(report.reason) end

			  -- Ask before reloading
			  local kinds = dass.addon.detect_kinds(".agents/tools/build.py")
			  print(table.concat(kinds, ", "))   -- "tools"

			  -- A whole pack appears: create the folder, then rescan the packs
			  fs.create_dir(".agents/packs/new-pack/skills/x")
			  fs.write(".agents/packs/new-pack/skills/x/SKILL.md", body)
			  dass.addon.reload{ path = ".agents/packs/new-pack/skills/x/SKILL.md", operation = "create" }

			  -- Everything, including the pack folders
			  dass.addon.reload{ all = true }
			  dass.addon.reload()
			""";

		/// <inheritdoc/>
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["reload"] = new LuaCallbackFunction(Reload);
			ns["detect_kinds"] = new LuaCallbackFunction(DetectKinds);
			return null;
		}

		private LuaValue[] Reload(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.addon.reload", "[target]");

			AddonKind kinds;
			string? reason;

			var target = args[0];
			if (target.IsNil)
			{
				kinds = AddonKind.All;
				reason = null;
			}
			else if (target.Type == LuaType.String)
			{
				(kinds, reason) = DetectPath(target.AsStringUnsafe(), FileOperation.Edit, null);
			}
			else if (target.Type == LuaType.Table)
			{
				(kinds, reason) = ReadOptions(new LuaApiOptions(args.Call, target.AsTableUnsafe(), "target"));
			}
			else
			{
				throw args.Error("the argument must be a path string, an options table, or omitted.");
			}

			if (kinds != AddonKind.None)
				invalidator.Reload(kinds);

			return [BuildReloadResult(kinds, reason)];
		}

		private LuaValue[] DetectKinds(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.addon.detect_kinds", "path", "[operation]", "[is_file]");
			var path = args.Require<string>(0);

			var operation = args.Optional<string>(1) is { } operationText
				? ParseOperation(operationText, "argument 2 (operation)", args.Call)
				: FileOperation.Edit;

			bool? isFile = args.Optional<bool>(2);

			var detected = impactDetector.Detect(path, isFile, operation);

			var names = new LuaTable();
			int index = 1;
			foreach (var (kind, name) in _kindNames)
				if ((detected & kind) == kind)
					names.Set(index++, new LuaValue(name));

			return [names];
		}

		/// <summary>
		/// Reads the options table of <c>dass.addon.reload</c> into the set of kinds to reload.
		/// </summary>
		private (AddonKind Kinds, string? Reason) ReadOptions(LuaApiOptions options)
		{
			var kinds = AddonKind.None;

			if (options.Optional<bool>("all") == true)
				kinds |= AddonKind.All;

			if (options.Optional<bool>("pack") == true)
				kinds |= AddonKind.Pack;

			string? reason = null;

			if (options.Optional<string>("path") is { } path && !string.IsNullOrWhiteSpace(path))
			{
				var operation = options.Optional<string>("operation") is { } operationText
					? ParseOperation(operationText, "operation", options.Call)
					: FileOperation.Edit;

				var detected = impactDetector.Detect(path, options.Optional<bool>("is_file"), operation);

				if (detected == AddonKind.None)
					reason = $"'{path}' is not inside an addon folder reachable from this chat.";
				else
					kinds |= detected;
			}

			if (options.Optional<LuaTable>("kinds") is { } list)
			{
				for (int index = 1; index <= list.Length; index++)
					kinds |= ParseKindName(list.Get(index), options);
			}

			// A reason is only worth reporting when it explains an actual no-op; a partial detection stays silent.
			reason = kinds == AddonKind.None
				? reason ?? "nothing in the arguments named an addon type reachable from this chat."
				: null;

			return (kinds, reason);
		}

		private (AddonKind Kinds, string? Reason) DetectPath(string path, FileOperation operation, bool? isFile)
		{
			var detected = impactDetector.Detect(path, isFile, operation);

			return detected == AddonKind.None
				? (AddonKind.None, $"'{path}' is not inside an addon folder reachable from this chat.")
				: (detected, null);
		}

		private LuaTable BuildReloadResult(AddonKind kinds, string? reason)
		{
			var names = new LuaTable();
			int index = 1;
			foreach (var (kind, name) in _kindNames)
				if ((kinds & kind) == kind)
					names.Set(index++, new LuaValue(name));

			var result = new LuaTable();
			result.Set("kinds", names);
			result.Set("reloaded", kinds != AddonKind.None ? LuaValue.True : LuaValue.False);
			result.Set("reason", reason is null ? LuaValue.Nil : new LuaValue(reason));
			return result;
		}

		private AddonKind ParseKindName(LuaValue value, LuaApiOptions options)
		{
			if (value.Type != LuaType.String)
				throw options.Error("every entry of 'kinds' must be a string.");

			var text = value.AsStringUnsafe();
			if (_kindByName.TryGetValue(text, out var kind))
				return kind;

			var names = string.Join(", ", _kindNames.Select(entry => entry.Name));
			throw options.Error($"unknown addon type '{text}'. Valid types: {names}, all.");
		}

		private static FileOperation ParseOperation(string text, string subject, string call)
		{
			return text.Trim().ToLowerInvariant() switch
			{
				"create" => FileOperation.Create,
				"edit" => FileOperation.Edit,
				"delete" => FileOperation.Delete,
				_ => throw new LuaRuntimeException($"{call}: {subject} must be one of: create, edit, delete.")
			};
		}

		/// <summary>
		/// Builds the rendering order of the kinds: pack first, then the registered kinds in enum order, each named
		/// by the first registered addon type descriptor that carries it.
		/// </summary>
		private static List<(AddonKind Kind, string Name)> BuildKindNames(
			IEnumerable<IAddonTypeDescriptor> descriptors)
		{
			var nameByKind = new Dictionary<AddonKind, string>();
			foreach (var descriptor in descriptors.OrderBy(entry => entry.Type, IdentifierIgnoreCaseComparer.Instance))
				nameByKind.TryAdd(descriptor.Kind, descriptor.Type);

			var names = new List<(AddonKind, string)> { (AddonKind.Pack, "pack") };
			names.AddRange(nameByKind
				.OrderBy(entry => (int)entry.Key)
				.Select(entry => (entry.Key, entry.Value)));
			return names;
		}

		/// <summary>
		/// Builds the type-name lookup: every descriptor type, its singular form as an alias, plus "pack" and "all".
		/// </summary>
		private static Dictionary<string, AddonKind> BuildKindByName(
			IEnumerable<IAddonTypeDescriptor> descriptors)
		{
			var kinds = new Dictionary<string, AddonKind>(IdentifierIgnoreCaseComparer.Instance)
			{
				["pack"] = AddonKind.Pack,
				["all"] = AddonKind.All
			};

			foreach (var descriptor in descriptors)
			{
				var name = descriptor.Type;
				kinds.TryAdd(name, descriptor.Kind);
				if (name.Length > 1 && name.EndsWith('s'))
					kinds.TryAdd(name[..^1], descriptor.Kind);
			}

			return kinds;
		}
	}
}
