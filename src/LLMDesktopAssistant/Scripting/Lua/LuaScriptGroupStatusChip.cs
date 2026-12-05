using Avalonia.Media;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;
using Material.Icons;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The chip of a group card that counts the scripts of the group in one problem state.
	/// </summary>
	/// <remarks>
	/// Children of a group are collapsed by default, so their own chips are invisible until the group is expanded:
	/// the aggregate is what makes a broken script discoverable in a long list. One chip per state instead of one
	/// combined count, because the two states need different fixes.
	/// </remarks>
	public sealed class LuaScriptGroupStatusChip : AddonCardElementBase, IAddonCardSeverityChip
	{
		private readonly LuaScriptTree _tree;
		private readonly ImmutableList<LuaScriptInfo> _addons;
		private readonly LuaScriptLoadState _state;

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaScriptGroupStatusChip"/> class.
		/// </summary>
		/// <param name="tree">The script tree of the chat.</param>
		/// <param name="addons">The addons of the group.</param>
		/// <param name="state">The state this chip counts: failed or blocked.</param>
		public LuaScriptGroupStatusChip(LuaScriptTree tree, ImmutableList<LuaScriptInfo> addons,
			LuaScriptLoadState state)
		{
			_tree = tree;
			_addons = addons;
			_state = state;

			Refresh(tree.Statuses);
			_tree.StatusesChanged += OnStatusesChanged;
		}

		/// <inheritdoc/>
		public bool IsVisible
		{
			get;
			private set => SetProperty(ref field, value);
		}

		/// <inheritdoc/>
		public AddonCardChipSeverity Severity => _state == LuaScriptLoadState.Failed
			? AddonCardChipSeverity.Error
			: AddonCardChipSeverity.Warning;

		/// <inheritdoc/>
		public bool HasBorder => true;

		/// <inheritdoc/>
		public IBrush? Brush => null;

		/// <inheritdoc/>
		public double Opacity => 1;

		/// <inheritdoc/>
		public VisualIconKind? Icon => _state == LuaScriptLoadState.Failed
			? MaterialIconKind.AlertCircle
			: MaterialIconKind.LinkVariantOff;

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

		private void OnStatusesChanged(IReadOnlyDictionary<string, LuaScriptLoadStatus> statuses) =>
			UIDispatcher.Post(() =>
			{
				if (!Disposed)
					Refresh(statuses);
			});

		private void Refresh(IReadOnlyDictionary<string, LuaScriptLoadStatus> statuses)
		{
			var names = new List<string>();

			foreach (var addon in _addons)
			{
				// Native hosts never carry the diagnostics of a file addon.
				if (addon.IsNative)
					continue;
				if (!statuses.TryGetValue(addon.Key, out var status) || status.State != _state)
					continue;

				names.Add(addon.Name);
			}

			IsVisible = names.Count > 0;
			if (names.Count == 0)
				return;

			var key = _state == LuaScriptLoadState.Failed
				? "card.scripts.group.failed"
				: "card.scripts.group.blocked";

			Label = Locale.GetConstKey(Locale.Format(key, names.Count));
			ToolTip = Locale.GetConstKey(string.Join('\n', names));
		}
	}
}
