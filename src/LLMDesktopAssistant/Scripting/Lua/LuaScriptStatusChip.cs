using Avalonia.Media;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;
using Material.Icons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The chip that shows the load state of one script of the chat.
	/// </summary>
	/// <remarks>
	/// The chip follows the tree instead of the card being rebuilt, so a script that fails while the settings page
	/// is open turns red where the user is looking. It hides itself for the states the card has nothing to say
	/// about, which is why the chip element carries a live <see cref="IAddonCardChip.IsVisible"/>. The colour is a
	/// severity, not a brush: the card view maps it onto the Status roles of the theme.
	/// </remarks>
	public sealed class LuaScriptStatusChip : AddonCardElementBase, IAddonCardSeverityChip
	{
		private readonly LuaScriptTree _tree;
		private readonly bool _isNative;
		private LuaScriptLoadStatus _status;

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaScriptStatusChip"/> class.
		/// </summary>
		/// <param name="tree">The script tree of the chat.</param>
		/// <param name="scriptKey">The key of the script the chip reports on.</param>
		/// <param name="isNative">Whether the script is a native API host.</param>
		public LuaScriptStatusChip(LuaScriptTree tree, string scriptKey, bool isNative)
		{
			_tree = tree;
			_isNative = isNative;
			ScriptKey = scriptKey;
			_status = tree.GetStatus(scriptKey, isNative);

			Refresh();
			_tree.StatusesChanged += OnStatusesChanged;
		}

		/// <summary>
		/// Gets the key of the script the chip reports on.
		/// </summary>
		public string ScriptKey { get; }

		/// <inheritdoc/>
		public bool IsVisible
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <inheritdoc/>
		public AddonCardChipSeverity Severity
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <inheritdoc/>
		public bool HasBorder => true;

		/// <inheritdoc/>
		public IBrush? Brush => null;

		/// <inheritdoc/>
		public double Opacity => 1;

		/// <inheritdoc/>
		public VisualIconKind? Icon
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <inheritdoc/>
		public LocaleKeyBase? Label
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <inheritdoc/>
		public LocaleKeyBase? ToolTip
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <inheritdoc/>
		public object? Content => null;

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_tree.StatusesChanged -= OnStatusesChanged;
		}

		private void OnStatusesChanged(IReadOnlyDictionary<string, LuaScriptLoadStatus> statuses)
		{
			// The pass runs on a timer thread; the chip is a UI object and has to be updated on the dispatcher,
			// which is inline when no application owns the process.
			UIDispatcher.Post(() =>
			{
				if (Disposed)
					return;

				_status = statuses.TryGetValue(ScriptKey, out var status)
					? status
					: LuaScriptLoadStatus.Unknown(ScriptKey, _isNative);

				Refresh();
			});
		}

		private void Refresh()
		{
			IsVisible = LuaScriptStatusText.IsShown(_status);
			Icon = LuaScriptStatusText.Icon(_status);
			Label = LuaScriptStatusText.Label(_status);
			ToolTip = LuaScriptStatusText.ToolTip(_status);
			Severity = LuaScriptStatusText.Severity(_status);
		}
	}
}
