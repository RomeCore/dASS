using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Additional.Chat;
using LLMDesktopAssistant.LLM.MVVM.Additional.Tool;
using LLMDesktopAssistant.Utils.Attachments;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The Lua view of a host's additional data: which entries a script can see, what kind each entry is, and how
	/// an index, a replacement key or a handle resolves to one of them.
	/// </summary>
	/// <remarks>
	/// Only the entries a Lua script can own are listed: message parts, the payloads an attachable handle produced
	/// and custom values. Engine-internal data (prompt anchors, token cost, checkpoints, agent markers) stays
	/// hidden, so it never becomes part of the Lua contract.
	/// </remarks>
	internal static class LuaAttachmentListing
	{
		/// <summary>
		/// The kind of a message part (a chip or a native attachment part).
		/// </summary>
		public const string PartKind = "part";

		/// <summary>
		/// Lists the entries a script may see, in collection order.
		/// </summary>
		/// <param name="host">The chat, message or tool call holding the attachments.</param>
		/// <returns>The visible entries.</returns>
		public static List<AdditionalChatData> Collect(IChatAttachmentHost host)
			=> [.. host.GetAttachments().OfType<AdditionalChatData>().Where(entry => KindOf(entry) is not null)];

		/// <summary>
		/// Gets the kind of an entry, or <see langword="null"/> when the entry is hidden from scripts.
		/// </summary>
		/// <param name="entry">The attached entry.</param>
		/// <returns>The kind string, or <see langword="null"/>.</returns>
		public static string? KindOf(AdditionalChatData entry) => entry switch
		{
			AdditionalMessagePart => PartKind,
			AdditionalChatDataItemBase envelope => KindOfPayload(envelope.Content),
			_ => KindOfPayload(entry),
		};

		/// <summary>
		/// Gets the kind of the payload an entry presents.
		/// </summary>
		/// <param name="payload">The payload (the envelope's content, or the bare entry).</param>
		/// <returns>The kind string, or <see langword="null"/> when the payload is not meant for scripts.</returns>
		public static string? KindOfPayload(AdditionalChatData payload) => payload switch
		{
			AdditionalMessagePart => PartKind,
			ILuaAdditionalDataKind kind => kind.LuaKind,
			_ => null,
		};

		/// <summary>
		/// Gets the surface an entry is placed on, or <see langword="null"/> when it is a bare entry.
		/// </summary>
		/// <param name="entry">The attached entry.</param>
		/// <returns>The surface name, or <see langword="null"/>.</returns>
		public static string? SurfaceOf(AdditionalChatData entry) => entry switch
		{
			AdditionalChatDataInputRailItem => LuaAttachmentDataOptions.RailSurface,
			AdditionalChatDataOverlayItem => LuaAttachmentDataOptions.OverlaySurface,
			AdditionalChatDataTabItem => LuaAttachmentDataOptions.TabSurface,
			AdditionalChatDataToolHeaderItem => LuaAttachmentDataOptions.HeaderSurface,
			_ => null,
		};

		/// <summary>
		/// Gets the payload an entry carries: an envelope stands for its content, anything else for itself.
		/// </summary>
		/// <param name="entry">The attached entry.</param>
		/// <returns>The payload.</returns>
		public static AdditionalChatData PayloadOf(AdditionalChatData entry)
			=> entry is AdditionalChatDataItemBase envelope ? envelope.Content : entry;

		/// <summary>
		/// Checks whether the host still holds this very entry.
		/// </summary>
		/// <param name="host">The host to inspect.</param>
		/// <param name="entry">The entry to look for.</param>
		/// <returns><see langword="true"/> when the entry is attached.</returns>
		public static bool Contains(IChatAttachmentHost host, AdditionalChatData entry)
			=> host.GetAttachments().Any(attachment => ReferenceEquals(attachment, entry));

		/// <summary>
		/// Resolves the key a script passed to <c>get_data</c>/<c>has_data</c>: a 1-based index, a replacement key,
		/// or a handle (an <c>additional_data</c> handle or the attachable handle the payload came from).
		/// </summary>
		/// <param name="host">The host holding the attachments.</param>
		/// <param name="dispatcher">The dispatcher that remembers what an attachable handle resolved to.</param>
		/// <param name="key">The argument the script passed.</param>
		/// <param name="call">The Lua call being executed, for the error message.</param>
		/// <returns>The matching entry, or <see langword="null"/> when nothing matches.</returns>
		public static AdditionalChatData? Find(IChatAttachmentHost host, LuaDataAttachmentDispatcher dispatcher,
			LuaValue key, string call)
		{
			if (key.IsNil)
				return null;

			if (key.TryUnwrapUserData() is { } handle)
			{
				return handle switch
				{
					LuaAdditionalData data => Contains(host, data.Entry) ? data.Entry : null,
					IChatAttachment attachable => ByPayload(host, dispatcher.TryGetResolved(attachable)),
					_ => throw InvalidKey(key, call),
				};
			}

			if (key.Type == LuaType.Number)
				return ByIndex(host, key.AsNumberUnsafe(), call);

			if (key.Type == LuaType.String)
			{
				var text = key.AsStringUnsafe();
				return Collect(host).FirstOrDefault(entry => entry.ReplacementKey == text);
			}

			throw InvalidKey(key, call);
		}

		/// <summary>
		/// Removes what the key names: every matching entry for a replacement key, the payload of the entry an
		/// index or an <c>additional_data</c> handle names, or everything an attachable handle attached.
		/// </summary>
		/// <param name="host">The host holding the attachments.</param>
		/// <param name="dispatcher">The dispatcher that remembers what an attachable handle resolved to.</param>
		/// <param name="key">The argument the script passed.</param>
		/// <param name="call">The Lua call being executed, for the error message.</param>
		/// <returns><see langword="true"/> when at least one payload was removed.</returns>
		public static bool Remove(IChatAttachmentHost host, LuaDataAttachmentDispatcher dispatcher,
			LuaValue key, string call)
		{
			if (key.IsNil)
				return false;

			if (key.TryUnwrapUserData() is { } handle)
			{
				return handle switch
				{
					LuaAdditionalData data => RemovePayload(host, data.Entry),
					IChatAttachment attachable => dispatcher.TryRemove(host, attachable),
					_ => throw InvalidKey(key, call),
				};
			}

			if (key.Type == LuaType.Number)
			{
				var entry = ByIndex(host, key.AsNumberUnsafe(), call);
				return entry is not null && RemovePayload(host, entry);
			}

			if (key.Type == LuaType.String)
			{
				var text = key.AsStringUnsafe();
				bool removed = false;
				foreach (var entry in Collect(host).Where(entry => entry.ReplacementKey == text).ToList())
					removed |= RemovePayload(host, entry);

				return removed;
			}

			throw InvalidKey(key, call);
		}

		/// <summary>
		/// Removes every placement of the payload the entry belongs to, disposing it together with its envelopes.
		/// </summary>
		/// <param name="host">The host holding the attachments.</param>
		/// <param name="entry">The attached entry to remove.</param>
		/// <returns><see langword="true"/> when at least one attachment was removed.</returns>
		public static bool RemovePayload(IChatAttachmentHost host, AdditionalChatData entry)
		{
			if (!Contains(host, entry))
				return false;

			var payload = PayloadOf(entry);
			bool removed = false;

			foreach (var attachment in host.GetAttachments().ToList())
			{
				bool matches = attachment is AdditionalChatDataItemBase envelope
					? ReferenceEquals(envelope.Content, payload)
					: ReferenceEquals(attachment, payload);

				if (matches)
					removed |= host.RemoveAttachment(attachment);
			}

			return removed;
		}

		/// <summary>
		/// Checks whether two entries stand for the same attached item: the same object, or the same payload with
		/// the same key on the same surface.
		/// </summary>
		/// <param name="left">One entry.</param>
		/// <param name="right">The other entry.</param>
		/// <returns><see langword="true"/> when both stand for one item.</returns>
		public static bool IsSameEntry(AdditionalChatData left, AdditionalChatData right)
			=> ReferenceEquals(left, right) ||
				(ReferenceEquals(PayloadOf(left), PayloadOf(right)) &&
					left.ReplacementKey == right.ReplacementKey &&
					SurfaceOf(left) == SurfaceOf(right));

		private static AdditionalChatData? ByPayload(IChatAttachmentHost host, AdditionalChatData? payload)
			=> payload is null
				? null
				: Collect(host).FirstOrDefault(entry => ReferenceEquals(PayloadOf(entry), payload));

		private static AdditionalChatData? ByIndex(IChatAttachmentHost host, double index, string call)
		{
			if (index != Math.Floor(index))
				throw new LuaRuntimeException($"{call}: the index must be a whole number, got {index}.");

			var entries = Collect(host);
			return index >= 1 && index <= entries.Count ? entries[(int)index - 1] : null;
		}

		private static LuaRuntimeException InvalidKey(LuaValue key, string call)
			=> new($"{call}: the key must be a 1-based index, a replacement_key string or a handle, got {key.TypeName}.");
	}
}
