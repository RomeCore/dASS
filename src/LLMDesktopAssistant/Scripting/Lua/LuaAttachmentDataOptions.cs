using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Additional.Chat;
using LLMDesktopAssistant.LLM.MVVM.Additional.Tool;
using LLMDesktopAssistant.Scripting.Lua.API;
using LLMDesktopAssistant.Utils.Attachments;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The parsed options table of an attachable Lua call: where the resolved payload is shown and how it behaves.
	/// </summary>
	/// <remarks>
	/// Every member is an override, never a default: an option the script did not set leaves the payload as it is.
	/// A placement key without its surface is refused rather than silently dropped, because the author would have no
	/// way to find where the payload went - and a key that belongs to another surface is refused for the same reason.
	/// </remarks>
	public sealed class LuaAttachmentDataOptions : LuaAttachmentOptions
	{
		/// <summary>
		/// The surface that puts the payload on the input rail.
		/// </summary>
		public const string RailSurface = "rail";

		/// <summary>
		/// The surface that opens the payload as a floating window over the messages.
		/// </summary>
		public const string OverlaySurface = "overlay";

		/// <summary>
		/// The surface that puts the payload into a tab of the chat header, shown under it.
		/// </summary>
		public const string TabSurface = "tab";

		/// <summary>
		/// The surface that puts the payload into the tool call's header strip.
		/// </summary>
		public const string HeaderSurface = "header";

		private static readonly string[] _allowedKeys =
		[
			"visible", "temporary", "replacement_key", "surface", "horizontal", "vertical",
			"title", "closeable", "icon", "left", "top", "width", "height", "state",
		];

		/// <summary>
		/// Gets the value of <c>visible</c>, or <see langword="null"/> when it was not given.
		/// </summary>
		public bool? Visible { get; private init; }

		/// <summary>
		/// Gets the value of <c>temporary</c>, or <see langword="null"/> when it was not given.
		/// </summary>
		public bool? Temporary { get; private init; }

		/// <summary>
		/// Gets the key the payload replaces an older item by, or <see langword="null"/> when it was not given.
		/// </summary>
		public string? ReplacementKey { get; private init; }

		/// <summary>
		/// Gets the surface the payload was asked to appear on, or <see langword="null"/> when none was asked for.
		/// </summary>
		private string? Surface { get; init; }

		/// <summary>
		/// Gets the rail group the payload was asked for.
		/// </summary>
		private ChatInputRailHorizontalPlacement Horizontal { get; init; } = ChatInputRailHorizontalPlacement.Left;

		/// <summary>
		/// Gets the rail strip the payload was asked for.
		/// </summary>
		private ChatInputRailVerticalPlacement Vertical { get; init; } = ChatInputRailVerticalPlacement.Bottom;

		/// <summary>
		/// Gets the title of the overlay window or of the tab, or <see langword="null"/> when it was not given.
		/// </summary>
		private string? Title { get; init; }

		/// <summary>
		/// Gets the icon of the tab or of the window header, or <see langword="null"/> when it was not given.
		/// </summary>
		private string? Icon { get; init; }

		/// <summary>
		/// Gets the value of <c>closeable</c>, or <see langword="null"/> when it was not given.
		/// </summary>
		private bool? Closeable { get; init; }

		/// <summary>
		/// Gets the presentation state the window was asked for, or <see langword="null"/> when it was not given.
		/// </summary>
		private AdditionalChatDataOverlayState? State { get; init; }

		/// <summary>
		/// Gets the offset of the overlay window from the left edge of the messages area, as a fraction.
		/// </summary>
		private double? Left { get; init; }

		/// <summary>
		/// Gets the offset of the overlay window from the top edge of the messages area, as a fraction.
		/// </summary>
		private double? Top { get; init; }

		/// <summary>
		/// Gets the width of the overlay window, as a fraction of the messages area.
		/// </summary>
		private double? Width { get; init; }

		/// <summary>
		/// Gets the height of the overlay window, as a fraction of the messages area.
		/// </summary>
		private double? Height { get; init; }

		private LuaAttachmentDataOptions()
		{
		}

		/// <summary>
		/// Parses the argument the script passed in the options position.
		/// </summary>
		/// <param name="value">The options table, or <c>nil</c> when nothing was passed.</param>
		/// <param name="call">The Lua call being executed, for the error message.</param>
		/// <exception cref="LuaRuntimeException">The options table is malformed.</exception>
		public static LuaAttachmentDataOptions Parse(LuaValue value, string call)
		{
			if (value.IsNil)
				return new LuaAttachmentDataOptions();

			var options = new LuaApiOptions(call,
				OpenTable(value, call, _allowedKeys, "options must be a table."), "options");

			var surface = options.Optional<string>("surface");
			bool isRail = string.Equals(surface, RailSurface, StringComparison.Ordinal);
			bool isOverlay = string.Equals(surface, OverlaySurface, StringComparison.Ordinal);
			bool isTab = string.Equals(surface, TabSurface, StringComparison.Ordinal);
			bool isHeader = string.Equals(surface, HeaderSurface, StringComparison.Ordinal);

			if (surface is not null && !isRail && !isOverlay && !isTab && !isHeader)
				throw new LuaRuntimeException(
					$"{call}: options.surface '{surface}' is unknown. " +
					$"Supported: \"{RailSurface}\", \"{OverlaySurface}\", \"{TabSurface}\", \"{HeaderSurface}\".");

			var horizontal = options.Optional<string>("horizontal");
			var vertical = options.Optional<string>("vertical");
			var title = options.Optional<string>("title");
			var closeable = options.Optional<bool>("closeable");
			var state = options.Optional<string>("state");
			var icon = options.Optional<string>("icon");
			var left = ReadFraction(options, "left", call);
			var top = ReadFraction(options, "top", call);
			var width = ReadFraction(options, "width", call);
			var height = ReadFraction(options, "height", call);

			if (!isRail && (horizontal is not null || vertical is not null))
				throw new LuaRuntimeException(
					$"{call}: options.horizontal and options.vertical require options.surface = \"{RailSurface}\".");

			// A title and a close button belong to every framed surface, not only to the floating window.
			if ((title is not null || closeable is not null) && !isOverlay && !isTab)
				throw new LuaRuntimeException(
					$"{call}: options.title and options.closeable require " +
					$"options.surface = \"{OverlaySurface}\" or \"{TabSurface}\".");

			if (icon is not null && !isTab && !isOverlay)
				throw new LuaRuntimeException(
					$"{call}: options.icon requires " +
					$"options.surface = \"{OverlaySurface}\" or \"{TabSurface}\".");

			if (state is not null && !isOverlay)
				throw new LuaRuntimeException(
					$"{call}: options.state requires options.surface = \"{OverlaySurface}\".");

			List<string> overlayOnly = [];

			if (left is not null)
				overlayOnly.Add("left");

			if (top is not null)
				overlayOnly.Add("top");

			if (width is not null)
				overlayOnly.Add("width");

			if (height is not null)
				overlayOnly.Add("height");

			if (!isOverlay && overlayOnly.Count > 0)
				throw new LuaRuntimeException(
					$"{call}: options.{string.Join(", options.", overlayOnly)} require options.surface = \"{OverlaySurface}\".");

			return new LuaAttachmentDataOptions
			{
				Visible = options.Optional<bool>("visible"),
				Temporary = options.Optional<bool>("temporary"),
				ReplacementKey = options.Optional<string>("replacement_key"),
				Surface = surface,
				Horizontal = horizontal is null
					? ChatInputRailHorizontalPlacement.Left
					: ReadHorizontal(horizontal, call),
				Vertical = vertical is null
					? ChatInputRailVerticalPlacement.Bottom
					: ReadVertical(vertical, call),
				Title = title,
				Icon = icon,
				Closeable = closeable,
				State = state is null ? null : ReadState(state, call),
				Left = left,
				Top = top,
				Width = width,
				Height = height
			};
		}

		/// <summary>
		/// Applies the payload-level flags and, when a surface was asked for, wraps the payload for that surface.
		/// </summary>
		/// <param name="payload">The payload the handle resolved to.</param>
		/// <param name="hostKind">The host the payload is being appended to.</param>
		/// <param name="call">The Lua call being executed, for the error message.</param>
		/// <returns>The object to hand to the host.</returns>
		/// <exception cref="LuaRuntimeException">The surface is unavailable on this host, or the payload is already placed.</exception>
		public AdditionalChatData Apply(AdditionalChatData payload, LuaAttachmentHostKind hostKind, string call)
		{
			// A placed item would have to be searched for recursively and has no use: one payload, one surface.
			if (payload is AdditionalChatDataItemBase)
				throw new LuaRuntimeException($"{call}: the payload is already placed on a surface.");

			if (hostKind is LuaAttachmentHostKind.Input && Surface is not null)
				throw new LuaRuntimeException($"{call}: options.surface is not available on the chat input.");

			if (Surface is not null && payload is LuaValueAdditionalData)
				throw new LuaRuntimeException($"{call}: options.surface is not available for custom data.");

			if (Visible is { } visible)
				payload.IsVisible = visible;

			if (Temporary is { } temporary)
				payload.IsTemporary = temporary;

			// Written before the envelope is built: the envelope copies the payload's key when it is constructed.
			if (ReplacementKey is { } replacementKey)
				payload.ReplacementKey = replacementKey;

			if (Surface is null)
				return payload;

			if (string.Equals(Surface, HeaderSurface, StringComparison.Ordinal))
			{
				if (hostKind is LuaAttachmentHostKind.HeadlessToolCall)
					return payload;

				if (hostKind is not LuaAttachmentHostKind.ChatToolCall)
					throw new LuaRuntimeException(
						$"{call}: '{HeaderSurface}' is a tool-call surface - append it to a tool_call (dass.tool.current_call():append_data).");

				return new AdditionalChatDataToolHeaderItem
				{
					Content = payload,
					IsTemporary = payload.IsTemporary
				};
			}

			if (hostKind is not LuaAttachmentHostKind.Chat)
				throw new LuaRuntimeException(
					$"{call}: '{Surface}' is a chat surface - append it to dass.chat.");

			if (string.Equals(Surface, OverlaySurface, StringComparison.Ordinal))
				return new AdditionalChatDataOverlayItem
				{
					Content = payload,
					Title = Title,
					Icon = ReadIcon(Icon) ?? VisualIconKind.None,
					CanClose = Closeable ?? false,
					Left = Left,
					Top = Top,
					Width = Width,
					Height = Height,
					State = State ?? AdditionalChatDataOverlayState.Normal,
					// A temporary payload inside a persisted envelope is a row pointing at an object the database never saw.
					IsTemporary = payload.IsTemporary
				};

			if (string.Equals(Surface, TabSurface, StringComparison.Ordinal))
				return new AdditionalChatDataTabItem
				{
					Content = payload,
					Title = Title,
					Icon = ReadIcon(Icon) ?? VisualIconKind.None,
					CanClose = Closeable ?? false,
					// A temporary payload inside a persisted envelope is a row pointing at an object the database never saw.
					IsTemporary = payload.IsTemporary
				};

			return new AdditionalChatDataInputRailItem
			{
				Content = payload,
				HorizontalPlacement = Horizontal,
				VerticalPlacement = Vertical,
				// A temporary payload inside a persisted envelope is a row pointing at an object the database never saw.
				IsTemporary = payload.IsTemporary
			};
		}

		/// <summary>
		/// Checks whether the host already holds this key with this very payload, where appending would dispose the
		/// payload the new item is built from - a live terminal, for example, would die and come back dead.
		/// </summary>
		/// <param name="host">The host the item is about to be appended to.</param>
		/// <param name="item">The item the call is about to append.</param>
		/// <returns><see langword="true"/> when appending it again would replace an item holding the same payload.</returns>
		public static bool IsAlreadyAttached(IChatAttachmentHost host, AdditionalChatData item)
		{
			if (item.ReplacementKey is not { } key)
				return false;

			foreach (var attachment in host.GetAttachments())
			{
				if (attachment is not AdditionalChatData existing || existing.ReplacementKey != key)
					continue;

				if (ReferenceEquals(existing, item))
					return true;

				return existing is AdditionalChatDataItemBase left && item is AdditionalChatDataItemBase right
					&& ReferenceEquals(left.Content, right.Content);
			}

			return false;
		}

		/// <summary>
		/// Parses the <c>state</c> option: <c>normal</c>, <c>collapsed</c> or <c>hidden</c>.
		/// </summary>
		/// <param name="state">The value the script passed.</param>
		/// <param name="call">The Lua call being executed, for the error message.</param>
		/// <returns>The window state.</returns>
		/// <exception cref="LuaRuntimeException">The name is not a window state.</exception>
		public static AdditionalChatDataOverlayState ReadState(string state, string call)
		{
			if (string.Equals(state, "normal", StringComparison.OrdinalIgnoreCase))
				return AdditionalChatDataOverlayState.Normal;

			if (string.Equals(state, "collapsed", StringComparison.OrdinalIgnoreCase))
				return AdditionalChatDataOverlayState.Collapsed;

			if (string.Equals(state, "hidden", StringComparison.OrdinalIgnoreCase))
				return AdditionalChatDataOverlayState.Hidden;

			throw new LuaRuntimeException($"{call}: state '{state}' is unknown. Supported: \"normal\", \"collapsed\", \"hidden\".");
		}

		/// <summary>
		/// Formats a window state as the lowercase name the Lua API speaks.
		/// </summary>
		/// <param name="state">The state to format.</param>
		/// <returns><c>normal</c>, <c>collapsed</c> or <c>hidden</c>.</returns>
		public static string FormatState(AdditionalChatDataOverlayState state) => state switch
		{
			AdditionalChatDataOverlayState.Collapsed => "collapsed",
			AdditionalChatDataOverlayState.Hidden => "hidden",
			_ => "normal",
		};

		private static ChatInputRailHorizontalPlacement ReadHorizontal(string name, string call)
		{
			if (string.Equals(name, "left", StringComparison.OrdinalIgnoreCase))
				return ChatInputRailHorizontalPlacement.Left;

			if (string.Equals(name, "right", StringComparison.OrdinalIgnoreCase))
				return ChatInputRailHorizontalPlacement.Right;

			throw new LuaRuntimeException($"{call}: options.horizontal must be \"left\" or \"right\".");
		}

		private static ChatInputRailVerticalPlacement ReadVertical(string name, string call)
		{
			if (string.Equals(name, "top", StringComparison.OrdinalIgnoreCase))
				return ChatInputRailVerticalPlacement.Top;

			if (string.Equals(name, "bottom", StringComparison.OrdinalIgnoreCase))
				return ChatInputRailVerticalPlacement.Bottom;

			throw new LuaRuntimeException($"{call}: options.vertical must be \"top\" or \"bottom\".");
		}

		/// <summary>
		/// Reads a fraction member: a number in 0..1, or <see langword="null"/> when the script did not set it.
		/// </summary>
		/// <exception cref="LuaRuntimeException">The member holds a value of another type or outside the range.</exception>
		private static double? ReadFraction(LuaApiOptions options, string key, string call)
		{
			if (options.Optional<double>(key) is not { } number)
				return null;

			if (number is >= 0 and <= 1)
				return number;

			throw new LuaRuntimeException($"{call}: options.{key} must be between 0 and 1.");
		}
	}
}
