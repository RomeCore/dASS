using AsyncLua;
using AsyncLua.Values;
using Avalonia.Threading;
using LLMDesktopAssistant.Controls;
using LLMDesktopAssistant.MVVM.Dynamic;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for creating dynamic UI controls: <c>dass.ui.*</c>.
	/// A created control is a pure descriptor (a <c>uicontrol</c> handle) that is rendered once it is
	/// appended to a host with <c>append_data()</c>.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiUi : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-ui";

		/// <inheritdoc/>
		public override string Description => "Builds declarative AXAML controls bound to a Lua view model through dass.ui.create_control, rendered once attached to a chat, a message or a tool call.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-ui");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-ui.description");

		/// <inheritdoc />
		public override string? Namespace => "dass.ui";

		/// <inheritdoc />
		public override string? Manuals => """
			--- dass.ui - dynamic UI creation API

			Creates dynamic Avalonia UI controls from AXAML markup bound to a Lua table (a dynamic
			view model). The created control is a uicontrol handle; it renders only after it is
			appended to a host (a chat, a message or the current tool call) with append_data().

			FUNCTIONS:

			--- dass.ui.create_control(axaml, view_model) -> uicontrol
			  Parses nothing yet: it packs the AXAML source and the view model into a uicontrol handle.
			  The control is rendered later, inside the tool call UI, on the UI thread.

			  Parameters:
			    - axaml: string - AXAML markup (reflection bindings, i.e. `{Binding key}`).
			      Do not use compiled bindings or x:DataType.
			    - view_model: table or nil - the dynamic view model:
			        * table - a Lua table exposed as a dynamic view model. String keys become
			          bindable members, function values become commands, nested tables become nested
			          view models. The injected helpers `data:set(name, value)` and `data:notify(name)`
			          and the optional `__changed(self, name, old, new)` callback drive reactivity.
			          An image handle (image.load / image.create) is a value like any other: bind it to
			          Image.Source. A table of images binds as an ItemsControl list, one image per item
			          bound with {Binding}.
			        * nil - an empty view model (useful for purely static markup).

			  Returns: uicontrol handle - pass it to append_data(), e.g. dass.tool.current_call():append_data(ui).

			--- async dass.ui.validate_axaml(axaml) -> string or nil
			  Parses AXAML source code on the UI thread and returns an error if parsing was failed.
			  This function is async because it waits for UI thread dispatch.

			  Returns: string - error, nil - success

			METHODS (on the returned uicontrol):

			--- ui:set_axaml(axaml)
			  Replaces the AXAML markup of this handle and re-renders every control that was appended
			  from it (the whole visual tree is rebuilt). Equivalent to `ui.axaml = axaml`.
			  The dynamic view model stays the same, so the new markup is bound to the same data.
			  Parameters:
			    - axaml: string - the new AXAML markup (reflection bindings, as in create_control).

			NOTES:
			  - Static text localizes itself inside the markup: declare
				xmlns:loc="using:LLMDesktopAssistant.Localization" and write Text="{loc:Loc 'my-tool.title'}".
				The markup extension re-resolves when the language changes, so that text needs no Lua code at all.
			  - The handle is reusable: the same uicontrol may be appended multiple times.
			  - The AXAML source is mutable (ui:set_axaml); the view model is fixed at creation.
			  - Images survive a chat reload together with the view model: an image member is shown
			    again after the widget is restored.
			  - `set` and `notify` are injected only when `dass.ui.create_control` is called: don't be
			    dumb and call vm:set("mykey", 10) before control creation.
			  - `set` and `notify` are not injected into a table that is an array. To change a list,
			    replace the whole member: vm:set("gallery", newArray).
			  - Commands survive a chat reload: a Lua function is stored as bytecode together with the
			    view model data and revived when the widget is restored. What does NOT survive: upvalues
			    and the environment. A captured local comes back as nil, while globals (dass.*, your own
			    scripts' namespaces) resolve normally against the chat's current state. So write commands
			    as `function(self, ...)` and keep their state in the table itself - `self` is the restored
			    view model and the only state a revived function still has:
			    
			        counter = 0,
			        bump = function(self)
			          self:set('counter', self.counter + 1)   -- survives
			        end
			    
			    Don't rely on a captured `local` or on a function value that is not Lua code (an API
			    callback), those are session-only and come back missing.

			EXAMPLES:

			  local vm = {
			    title = "Weather",
			    temperature = "22°C",
			    refresh = function(self)
			      -- ... update vm ...
			      vm:set("temperature", "23°C")
			    end
			  }
			  local ui = dass.ui.create_control([[
			    <StackPanel xmlns="https://github.com/avaloniaui" Spacing="4">
			      <TextBlock Text="{Binding title}" FontWeight="Bold"/>
			      <TextBlock Text="{Binding temperature}"/>
			      <Button Content="Refresh" Command="{Binding refresh}"/>
			    </StackPanel>
			  ]], vm)

			  dass.tool.current_call():append_data(ui)

			  -- Later: swap the markup in place (same view model).
			  ui.axaml = [[
			    <StackPanel xmlns="https://github.com/avaloniaui" Spacing="4">
			      <TextBlock Text="{Binding title}" FontStyle="Italic"/>
			    </StackPanel>
			  ]]

			  -- Validate on markup creation
			  local err = await dass.ui.validate_axaml(axaml)
			  if err then
			      print("Validation failure: " .. err)
			      return
			  end
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["create_control"] = new LuaCallbackFunction(CreateControl);
			ns["validate_axaml"] = new LuaCallbackFunction(ValidateAxaml);
			return null;
		}

		private static LuaValue[] CreateControl(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.ui.create_control", "axaml", "[view_model]");
			var xaml = args.Require<string>(0);
			if (string.IsNullOrWhiteSpace(xaml))
				throw args.Error("argument 1 (axaml) must be a non-empty string.");

			DynamicViewModel viewModel;
			var viewModelArg = args[1];
			if (viewModelArg.IsNil)
				viewModel = new DictionaryDynamicViewModel();
			else if (viewModelArg.Type == LuaType.Table)
				// The control outlives the call that created it: by the time a button is clicked, the turn this
				// context came from is over and its token belongs to a disposed source. A callback is not part of
				// any turn, so it runs without one.
				viewModel = new LuaValueDynamicViewModel(viewModelArg.AsTableUnsafe(), ctx.WithoutCancellation());
			else
				throw args.Error("argument 2 (view_model) must be a table or nil.");

			var control = new LuaUiControl(xaml, viewModel);
			var userData = new LuaUserData(control, "uicontrol")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaUiControl)),
			};
			return [userData];
		}

		private static async Task<LuaValue[]> ValidateAxaml(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.ui.validate_axaml", "axaml");
			var axaml = args.Require<string>(0);
			if (string.IsNullOrWhiteSpace(axaml))
				throw args.Error("argument 1 (axaml) must be a non-empty string.");

			string? result = null;
			await UIDispatcher.InvokeAsync(() =>
			{
				try
				{
					_ = DynamicAxamlControl.CompileAxaml(axaml);
				}
				catch (Exception ex)
				{
					result = ex.Message;
				}
			});
			return [string.IsNullOrEmpty(result) ? LuaValue.Nil : new LuaValue(result)];
		}
	}
}
