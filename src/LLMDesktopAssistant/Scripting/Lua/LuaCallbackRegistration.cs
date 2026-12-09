using AsyncLua;
using AsyncLua.Values;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// One Lua function registered using native API. Can be unregistered.
	/// </summary>
	public class LuaCallbackRegistration
	{
		private readonly ILuaCallbackOwner _owner;

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaCallbackRegistration"/> class.
		/// </summary>
		/// <param name="owner">The owner of the callback.</param>
		/// <param name="function">The function to run.</param>
		/// <param name="context">The calling context the function was registered from.</param>
		public LuaCallbackRegistration(ILuaCallbackOwner owner, LuaFunction function, LuaCallingContext context)
		{
			_owner = owner;
			Function = function;
			Context = context;
		}

		/// <summary>
		/// The function of the callback.
		/// </summary>
		[LuaHidden]
		public LuaFunction Function { get; }

		/// <summary>
		/// The calling context the function was registered from.
		/// </summary>
		[LuaHidden]
		public LuaCallingContext Context { get; }

		/// <summary>
		/// Whether the callback will be run when requested.
		/// </summary>
		public bool Registered => _owner.Contains(this);

		/// <summary>
		/// Removes the registration from the registry.
		/// </summary>
		/// <returns><see langword="true"/> when it was registered.</returns>
		public bool Cancel() => _owner.Unregister(this);

		/// <summary>
		/// Wraps the registration into a <c>callback_registration</c> userdata.
		/// </summary>
		[LuaHidden]
		public static LuaUserData Wrap(LuaCallbackRegistration hook)
			=> new(hook, "callback_registration")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaCallbackRegistration))
			};
	}
}
