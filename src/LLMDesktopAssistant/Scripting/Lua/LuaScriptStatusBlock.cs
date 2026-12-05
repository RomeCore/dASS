using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Addons.MVVM.Elements;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The block of the card that explains why a script is not loaded.
	/// </summary>
	/// <remarks>
	/// The block is added to every card and hides itself through <see cref="IAddonCardBlock.IsExpanded"/>: an inline
	/// block that is collapsed occupies no space and adds no toggle, which is the only shape the card panel offers
	/// for an element that appears and disappears on its own.
	/// </remarks>
	public sealed class LuaScriptStatusBlock : AddonCardBlock
	{
		private readonly LuaScriptTree _tree;
		private readonly bool _isNative;
		private readonly AddonCardBodyTextViewModel _body;
		private LuaScriptLoadStatus _status;

		/// <summary>
		/// Initializes a new instance of the <see cref="LuaScriptStatusBlock"/> class.
		/// </summary>
		/// <param name="tree">The script tree of the chat.</param>
		/// <param name="scriptKey">The key of the script the block reports on.</param>
		/// <param name="isNative">Whether the script is a native API host.</param>
		public LuaScriptStatusBlock(LuaScriptTree tree, string scriptKey, bool isNative)
		{
			_tree = tree;
			_isNative = isNative;
			ScriptKey = scriptKey;
			_status = tree.GetStatus(scriptKey, isNative);
			_body = new AddonCardBodyTextViewModel(string.Empty);

			Title = Locale.GetKey("card.scripts.status.block.title");
			Visibility = AddonCardBlockVisibility.Inline;
			Content = _body;

			Refresh();
			_tree.StatusesChanged += OnStatusesChanged;
		}

		/// <summary>
		/// Gets the key of the script the block reports on.
		/// </summary>
		public string ScriptKey { get; }

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
				_tree.StatusesChanged -= OnStatusesChanged;
		}

		private void OnStatusesChanged(IReadOnlyDictionary<string, LuaScriptLoadStatus> statuses)
		{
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
			// Only a problem is worth the space: a loaded script is already covered by the chip.
			IsExpanded = LuaScriptStatusText.IsShown(_status) && _status.IsProblem;
			_body.Text = LuaScriptStatusText.Body(_status);
		}
	}
}
