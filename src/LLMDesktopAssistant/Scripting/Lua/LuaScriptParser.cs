using System.Collections.Immutable;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Parsers;
using LLMDesktopAssistant.Addons.Parsers.Frontmatter;
using LLMDesktopAssistant.Services;
using LLMDesktopAssistant.StructuredValues.Parameterization;

namespace LLMDesktopAssistant.Scripting.Lua
{
	[Service(typeof(IAddonFileParser<LuaScriptInfo>))]
	public class LuaScriptParser(IParameterSchemaParserManager paramsSchemaParser)
		: FrontmatterBasedAddonParser<LuaScriptInfo, LuaScriptChange>(paramsSchemaParser)
	{
		/// <inheritdoc/>
		protected override bool SupportsParamsSchema => true;

		protected override AddonParserDescriptor GetDescriptorFor(string content, AddonPathInfo fileInfo)
		{
			return new AddonParserDescriptor
			{
				FrontmatterStart = "--[[",
				FrontmatterEnd = "]]",
				RequiresFrontmatter = true,
				UseMarkdownFallback = false
			};
		}

		protected override void Populate(LuaScriptInfo addon, AddonFrontmatterDocument frontmatter, ref AddonDiagnostic? diagnostic)
		{
			base.Populate(addon, frontmatter, ref diagnostic);

			addon.IsNative = false;
			addon.Namespace = frontmatter.Get<string?>("namespace");
			addon.Manuals = frontmatter.Get<string?>("manuals");
			addon.Dependencies = frontmatter.Get("dependencies", ImmutableList<AddonDependency>.Empty);
			addon.OptionalDependencies = frontmatter.Get("optional-dependencies", ImmutableList<AddonDependency>.Empty);

			addon.Loader = (globals, ns, lua) =>
			{
				globals["_NS"] = ns is null ? LuaValue.Nil : new LuaValue(ns);
				try
				{
					return BuildCleanup(lua.Execute(addon.Body), globals, ns, lua);
				}
				finally
				{
					globals.Remove("_NS");
				}
			};
		}

		/// <summary>
		/// Turns the value the body returned into the handlers the platform calls on update and on disable.
		/// </summary>
		/// <remarks>
		/// A body returns nothing, one function that serves both roles, or <c>before_update, before_disable</c>.
		/// Anything else fails the load instead of being guessed at, since a silently ignored handler leaks every
		/// resource the script registered.
		/// </remarks>
		internal static LuaScriptCleanup? BuildCleanup(LuaValue[] result, LuaTable globals, LuaTable? ns, LuaService lua)
		{
			if (result.Length > 2)
				throw new InvalidOperationException(
					$"A Lua script may return at most two cleanup handlers (before_update, before_disable), got {result.Length} values.");

			LuaFunction? beforeUpdate = null;
			LuaFunction? beforeDisable = null;

			for (var index = 0; index < result.Length; index++)
			{
				var value = result[index];
				if (value.IsNil)
					continue;
				if (value.Type != LuaType.Function)
					throw new InvalidOperationException(
						$"Cleanup handler #{index + 1} must be a function, got '{value.TypeName}'.");

				if (index == 0)
					beforeUpdate = value.AsFunctionUnsafe();
				else
					beforeDisable = value.AsFunctionUnsafe();
			}

			if (beforeUpdate is null && beforeDisable is null)
				return null;

			// One returned handler serves both roles. Two are taken literally, so `return nil, fn` means "nothing on
			// update, fn on disable" instead of quietly promoting fn to the update slot as well.
			if (result.Length == 1)
				beforeDisable = beforeUpdate;

			// An empty slot stays empty: wrapping a missing handler would produce a delegate that fails when the
			// platform calls it, and would make the slot look filled in the logs.
			return new LuaScriptCleanup(
				beforeUpdate is null ? null : WrapHandler(beforeUpdate, globals, ns, lua),
				beforeDisable is null ? null : WrapHandler(beforeDisable, globals, ns, lua));
		}

		/// <summary>
		/// Binds a handler to the namespace it was published for, so the handler sees the same <c>_NS</c> the body did.
		/// </summary>
		private static Action<bool> WrapHandler(LuaFunction handler, LuaTable globals, LuaTable? ns, LuaService lua) =>
			isDisable =>
			{
				globals["_NS"] = ns is null ? LuaValue.Nil : new LuaValue(ns);
				try
				{
					handler.Invoke(lua.GetState().CreateContext(globals), new LuaValue[] { LuaValue.FromBoolean(isDisable) });
				}
				finally
				{
					globals.Remove("_NS");
				}
			};
	}
}
