using AsyncLua.Values;
using LiteDB;
using LLMDesktopAssistant.Scripting.Lua;
using LLMDesktopAssistant.StructuredValues.Converters;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.MVVM.Additional
{
	/// <summary>
	/// Additional chat data holding an arbitrary Lua value as a BSON snapshot.
	/// </summary>
	/// <remarks>
	/// Paid by the Lua API <c>append_data()</c> when the argument is not an attachable handle. The value travels
	/// through the tolerant node converters: images and functions are kept as markers and revived on read (a
	/// function loses its upvalues). The item renders nothing, so it starts invisible.
	/// </remarks>
	public class LuaValueAdditionalData : AdditionalChatData, ILuaAdditionalDataKind, ILuaAdditionalDataPayload
	{
		private BsonValue _value = BsonValue.Null;

		/// <summary>
		/// Gets or sets the persisted BSON snapshot of the value.
		/// </summary>
		[ChangeTracker.Untracked]
		public BsonValue Value
		{
			get => _value;
			set
			{
				if (Equals(_value, value))
					return;

				_value = value;
				RaisePropertyChanged();
			}
		}

		/// <inheritdoc/>
		public string LuaKind => "value";

		/// <inheritdoc/>
		[BsonIgnore]
		[ChangeTracker.Untracked]
		public LuaValue Payload
		{
			get => ToLua(_value);
			set => Value = ToBson(value);
		}

		/// <summary>
		/// Initializes an invisible data item that carries no value yet.
		/// </summary>
		public LuaValueAdditionalData()
		{
			IsVisible = false;
		}

		/// <summary>
		/// Converts a Lua value into the BSON snapshot the item keeps, tolerating what Lua cannot represent.
		/// </summary>
		/// <param name="value">The value the script passed.</param>
		/// <returns>The snapshot to store.</returns>
		public static BsonValue ToBson(LuaValue value)
			=> value.ToReactiveNodeValue(tolerant: true).ToBsonValue();

		/// <summary>
		/// Converts the BSON snapshot back into a Lua value, reviving images and functions.
		/// </summary>
		/// <param name="value">The stored snapshot, or <see langword="null"/>.</param>
		/// <returns>The decoded value, or <c>nil</c> for a null snapshot.</returns>
		public static LuaValue ToLua(BsonValue? value)
			=> value is null || value.IsNull ? LuaValue.Nil : value.ToReactiveNodeValue().ToLuaValue();
	}
}
