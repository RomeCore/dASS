using AsyncLua;
using AsyncLua.Values;
using MediaColor = Avalonia.Media.Color;
using LLMDesktopAssistant.Controls.Icons;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Additional.Chat;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils.Attachments;
using RCLargeLanguageModels.Messages.Attachments;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// A handle over one entry of a host's additional data, exposed to Lua as the <c>additional_data</c> userdata.
	/// </summary>
	/// <remarks>
	/// The handle is a thin view: every property reads and writes the attached entry itself, so a change is seen
	/// by the UI and persisted at once. A property that does not apply to the entry's kind reads <c>nil</c> and
	/// refuses a write with an error naming the kind; a write to an entry that already left its host is refused
	/// the same way, while reads keep returning the last state.
	/// </remarks>
	public sealed class LuaAdditionalData
	{
		private readonly IChatAttachmentHost _host;
		private readonly AdditionalChatData _entry;

		private LuaAdditionalData(IChatAttachmentHost host, AdditionalChatData entry)
		{
			_host = host;
			_entry = entry;
		}

		/// <summary>
		/// Gets the attached entry the handle stands for.
		/// </summary>
		internal AdditionalChatData Entry => _entry;

		/// <summary>
		/// Wraps one attached entry into an <c>additional_data</c> userdata.
		/// </summary>
		/// <param name="host">The chat, message or tool call holding the entry.</param>
		/// <param name="entry">The attached entry.</param>
		/// <returns>The userdata wrapping the handle.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(IChatAttachmentHost host, AdditionalChatData entry)
			=> new(new LuaAdditionalData(host, entry), "additional_data")
			{
				Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaAdditionalData))
			};

		/// <summary>
		/// Gets the kind of the entry: <c>"part"</c>, <c>"uicontrol"</c>, <c>"terminal"</c> or <c>"value"</c>.
		/// </summary>
		public string Kind => LuaAttachmentListing.KindOf(_entry) ?? "unknown";

		/// <summary>
		/// Gets the surface the entry is placed on, or <c>nil</c> for a bare entry.
		/// </summary>
		public string? Surface
		{
			get => LuaAttachmentListing.SurfaceOf(_entry);
		}

		/// <summary>
		/// Gets or sets whether the entry is visible; for an envelope this is the effective visibility of the
		/// envelope and its payload, and a write sets both.
		/// </summary>
		public bool Visible
		{
			get => _entry is AdditionalChatDataItemBase envelope ? envelope.IsEffectivelyVisible : _entry.IsVisible;
			set
			{
				EnsureAttached();
				_entry.IsVisible = value;
				if (_entry is AdditionalChatDataItemBase envelope)
					envelope.Content.IsVisible = value;
			}
		}

		/// <summary>
		/// Gets or sets whether the entry is kept out of the database; an envelope carries its payload's flag.
		/// </summary>
		public bool Temporary
		{
			get => _entry.IsTemporary;
			set
			{
				EnsureAttached();
				_entry.IsTemporary = value;
				if (_entry is AdditionalChatDataItemBase envelope)
					envelope.Content.IsTemporary = value;
			}
		}

		/// <summary>
		/// Gets or sets the key the entry is replaced by; an envelope and its payload carry the same key.
		/// </summary>
		public string? ReplacementKey
		{
			get => _entry.ReplacementKey;
			set
			{
				EnsureAttached();
				_entry.ReplacementKey = value;
				if (_entry is AdditionalChatDataItemBase envelope)
					envelope.Content.ReplacementKey = value;
			}
		}

		/// <summary>
		/// Gets or sets the title of a part, an overlay window or a tab.
		/// </summary>
		public string? Title
		{
			get => _entry switch
			{
				AdditionalMessagePart part => part.ChipTitle?.Value,
				AdditionalChatDataOverlayItem overlay => overlay.Title,
				AdditionalChatDataTabItem tab => tab.Title,
				_ => null,
			};
			set
			{
				EnsureAttached();
				switch (_entry)
				{
					case AdditionalMessagePart part:
						part.ChipTitle = string.IsNullOrWhiteSpace(value) ? null : Locale.GetConstKey(value);
						break;
					case AdditionalChatDataOverlayItem overlay:
						overlay.Title = value;
						break;
					case AdditionalChatDataTabItem tab:
						tab.Title = value;
						break;
					default:
						throw NotApplicable("title");
				}
			}
		}

		/// <summary>
		/// Gets or sets the icon name of a part, an overlay window or a tab; <c>nil</c> clears it.
		/// </summary>
		public string? Icon
		{
			get => _entry switch
			{
				AdditionalMessagePart part => IconName(part.ChipIcon),
				AdditionalChatDataOverlayItem overlay => IconName(overlay.Icon),
				AdditionalChatDataTabItem tab => IconName(tab.Icon),
				_ => null,
			};
			set
			{
				EnsureAttached();
				var kind = ParseIcon(value);
				switch (_entry)
				{
					case AdditionalMessagePart part:
						part.ChipIcon = kind;
						break;
					case AdditionalChatDataOverlayItem overlay:
						overlay.Icon = kind ?? VisualIconKind.None;
						break;
					case AdditionalChatDataTabItem tab:
						tab.Icon = kind ?? VisualIconKind.None;
						break;
					default:
						throw NotApplicable("icon");
				}
			}
		}

		/// <summary>
		/// Gets or sets whether the user may close an overlay window or a tab, destroying its payload.
		/// </summary>
		public bool? Closeable
		{
			get => _entry switch
			{
				AdditionalChatDataOverlayItem overlay => overlay.CanClose,
				AdditionalChatDataTabItem tab => tab.CanClose,
				_ => null,
			};
			set
			{
				EnsureAttached();
				if (value is not { } closeable)
					throw new LuaRuntimeException("additional_data.closeable: a boolean is expected.");

				switch (_entry)
				{
					case AdditionalChatDataOverlayItem overlay:
						overlay.CanClose = closeable;
						break;
					case AdditionalChatDataTabItem tab:
						tab.CanClose = closeable;
						break;
					default:
						throw NotApplicable("closeable");
				}
			}
		}

		/// <summary>
		/// Gets or sets the state of an overlay window: <c>"normal"</c>, <c>"collapsed"</c> or <c>"hidden"</c>.
		/// </summary>
		public string? State
		{
			get => _entry is AdditionalChatDataOverlayItem overlay
				? LuaAttachmentDataOptions.FormatState(overlay.State)
				: null;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataOverlayItem overlay)
					throw NotApplicable("state");

				if (value is null)
					throw new LuaRuntimeException("additional_data.state: a string is expected.");

				overlay.State = LuaAttachmentDataOptions.ReadState(value, "additional_data");
			}
		}

		/// <summary>
		/// Gets or sets the left offset of an overlay window, as a fraction 0..1 of the messages area.
		/// </summary>
		public double? Left
		{
			get => (_entry as AdditionalChatDataOverlayItem)?.Left;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataOverlayItem overlay)
					throw NotApplicable("left");

				overlay.Left = ReadFraction("left", value);
			}
		}

		/// <summary>
		/// Gets or sets the top offset of an overlay window, as a fraction 0..1 of the messages area.
		/// </summary>
		public double? Top
		{
			get => (_entry as AdditionalChatDataOverlayItem)?.Top;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataOverlayItem overlay)
					throw NotApplicable("top");

				overlay.Top = ReadFraction("top", value);
			}
		}

		/// <summary>
		/// Gets or sets the width of an overlay window, as a fraction 0..1 of the messages area, or <c>nil</c> to hug
		/// the content.
		/// </summary>
		public double? Width
		{
			get => (_entry as AdditionalChatDataOverlayItem)?.Width;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataOverlayItem overlay)
					throw NotApplicable("width");

				overlay.Width = ReadFraction("width", value);
			}
		}

		/// <summary>
		/// Gets or sets the height of an overlay window, as a fraction 0..1 of the messages area, or <c>nil</c> to hug
		/// the content.
		/// </summary>
		public double? Height
		{
			get => (_entry as AdditionalChatDataOverlayItem)?.Height;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataOverlayItem overlay)
					throw NotApplicable("height");

				overlay.Height = ReadFraction("height", value);
			}
		}

		/// <summary>
		/// Gets or sets the side of the rail strip an input-rail entry is drawn on: <c>"left"</c> or <c>"right"</c>.
		/// </summary>
		public string? Horizontal
		{
			get => _entry is AdditionalChatDataInputRailItem rail
				? rail.HorizontalPlacement.ToString().ToLowerInvariant()
				: null;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataInputRailItem rail)
					throw NotApplicable("horizontal");

				rail.HorizontalPlacement = value?.ToLowerInvariant() switch
				{
					"left" => ChatInputRailHorizontalPlacement.Left,
					"right" => ChatInputRailHorizontalPlacement.Right,
					_ => throw new LuaRuntimeException("additional_data.horizontal must be \"left\" or \"right\"."),
				};
			}
		}

		/// <summary>
		/// Gets or sets the rail strip an input-rail entry is drawn in: <c>"top"</c> or <c>"bottom"</c>.
		/// </summary>
		public string? Vertical
		{
			get => _entry is AdditionalChatDataInputRailItem rail
				? rail.VerticalPlacement.ToString().ToLowerInvariant()
				: null;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalChatDataInputRailItem rail)
					throw NotApplicable("vertical");

				rail.VerticalPlacement = value?.ToLowerInvariant() switch
				{
					"top" => ChatInputRailVerticalPlacement.Top,
					"bottom" => ChatInputRailVerticalPlacement.Bottom,
					_ => throw new LuaRuntimeException("additional_data.vertical must be \"top\" or \"bottom\"."),
				};
			}
		}

		/// <summary>
		/// Gets or sets the accent color of a part as a hex string, e.g. <c>"#ff88cc"</c>.
		/// </summary>
		public string? Color
		{
			get => _entry is AdditionalMessagePart { ChipColor: { } color } ? FormatColor(color) : null;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalMessagePart part)
					throw NotApplicable("color");

				part.ChipColor = value is null ? null : ParseColor(value);
			}
		}

		/// <summary>
		/// Gets or sets the model-facing text a content part contributes.
		/// </summary>
		public string? Content
		{
			get => _entry is AdditionalMessageContentPart contentPart ? contentPart.Content : null;
			set
			{
				EnsureAttached();
				if (_entry is not AdditionalMessageContentPart contentPart)
					throw NotApplicable("content");

				contentPart.Content = value ?? string.Empty;
			}
		}

		/// <summary>
		/// Gets or sets the image a native-attachment part carries: an <c>image</c> handle on read and write, or
		/// <c>nil</c> when the part carries no image or is not an attachment part.
		/// </summary>
		public LuaValue Attachment
		{
			get => _entry is NativeAttachmentMessagePart { NativeAttachment: { } native }
				? ToImageHandle(native) ?? LuaValue.Nil
				: LuaValue.Nil;
			set
			{
				EnsureAttached();
				if (_entry is not NativeAttachmentMessagePart part)
					throw NotApplicable("attachment");

				if (value.IsNil)
				{
					part.NativeAttachment = null;
					return;
				}

				if (value.TryUnwrapUserData() is ILuaNativeAttachable attachable)
				{
					part.NativeAttachment = attachable.GetNativeAttachment();
					return;
				}

				throw new LuaRuntimeException(
					"additional_data.attachment: an image handle (image.load()/image.create()) or nil is expected.");
			}
		}

		/// <summary>
		/// Gets the live payload behind the entry: the <c>uicontrol</c> handle, the <c>terminal</c> handle or the custom
		/// value; <c>nil</c> for a part.
		/// </summary>
		/// <remarks>
		/// A write replaces the stored value of a custom-data entry and is refused for the other kinds - a
		/// <c>uicontrol</c> or <c>terminal</c> payload is a handle, changed through its own API.
		/// </remarks>
		public LuaValue Payload
		{
			get => LuaAttachmentListing.PayloadOf(_entry) is ILuaAdditionalDataPayload payload
				? payload.Payload
				: LuaValue.Nil;
			set
			{
				EnsureAttached();
				if (LuaAttachmentListing.PayloadOf(_entry) is not LuaValueAdditionalData data)
					throw NotApplicable("payload");

				data.Payload = value;
			}
		}

		/// <summary>
		/// Drops the explicit size of an overlay window, so it hugs its payload again.
		/// </summary>
		public void SizeToContent()
		{
			EnsureAttached();
			if (_entry is not AdditionalChatDataOverlayItem overlay)
				throw NotApplicable("size_to_content");

			overlay.Width = null;
			overlay.Height = null;
		}

		/// <summary>
		/// Detaches every placement of this entry's payload from the host, disposing it.
		/// </summary>
		/// <returns><see langword="true"/> when at least one attachment was removed; <see langword="false"/> when the
		/// entry had already left its host.</returns>
		public bool Remove() => LuaAttachmentListing.RemovePayload(_host, _entry);

		/// <summary>
		/// Determines whether two handles wrap the same attached entry.
		/// </summary>
		/// <param name="other">The other operand of the comparison.</param>
		/// <returns><see langword="true"/> when both handles stand for the same entry.</returns>
		[LuaMetamethod("__eq")]
		public bool IsSameItem(object? other)
			=> other is LuaAdditionalData handle && ReferenceEquals(handle._entry, _entry);

		/// <summary>
		/// Describes the handle for <c>tostring()</c>.
		/// </summary>
		/// <returns>The short description, e.g. <c>additional_data[uicontrol]</c>.</returns>
		[LuaMetamethod("__tostring")]
		public string Describe() => $"additional_data[{Kind}]";

		private void EnsureAttached()
		{
			if (!LuaAttachmentListing.Contains(_host, _entry))
				throw new LuaRuntimeException("additional_data: the item is no longer attached to its host.");
		}

		private LuaRuntimeException NotApplicable(string property)
			=> new($"additional_data.{property}: not applicable to a '{Kind}' item" +
				(Surface is { } surface ? $" on the '{surface}' surface." : "."));

		private static string? IconName(VisualIconKind? icon)
			=> icon is { IsNone: false } value ? value.ToString() : null;

		private static VisualIconKind? ParseIcon(string? name)
		{
			if (string.IsNullOrWhiteSpace(name))
				return null;

			try
			{
				var kind = VisualIconKind.Parse(name);
				if (!kind.IsNone && VisualIconDataHandler.Resolve(kind).IsOk)
					return kind;
			}
			catch
			{
				// Reported below with the same message.
			}

			throw new LuaRuntimeException($"additional_data.icon: '{name}' is not a known icon name.");
		}

		private static double? ReadFraction(string name, double? value)
		{
			if (value is null)
				return null;

			if (value is >= 0 and <= 1)
				return value;

			throw new LuaRuntimeException($"additional_data.{name} must be between 0 and 1.");
		}

		private static string FormatColor(MediaColor color)
			=> color.A == byte.MaxValue
				? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
				: $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

		private static MediaColor ParseColor(string text)
		{
			try
			{
				return MediaColor.Parse(text);
			}
			catch
			{
				throw new LuaRuntimeException($"additional_data.color: '{text}' is not a color - use a hex string like \"#ff88cc\".");
			}
		}

		private static LuaValue? ToImageHandle(IAttachment native)
		{
			if (native is not SerializableImageAttachment image || !TryParseDataUrl(image.Url, out var format, out var bytes))
				return null;

			return LuaImage.Wrap(LuaImage.FromSnapshot(bytes, format));
		}

		private static bool TryParseDataUrl(string? url, out string format, out byte[] bytes)
		{
			format = string.Empty;
			bytes = [];

			const string prefix = "data:image/";
			const string marker = ";base64,";

			if (url is null || !url.StartsWith(prefix, StringComparison.Ordinal))
				return false;

			int markerIndex = url.IndexOf(marker, prefix.Length, StringComparison.Ordinal);
			if (markerIndex < 0)
				return false;

			format = url[prefix.Length..markerIndex];
			try
			{
				bytes = Convert.FromBase64String(url[(markerIndex + marker.Length)..]);
				return bytes.Length > 0;
			}
			catch (FormatException)
			{
				return false;
			}
		}
	}
}
