using System.ComponentModel;
using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The footprint strip of a group card: one number, the sum of what the visible children cost at the rung each
	/// of them resolves to.
	/// </summary>
	/// <remarks>
	/// A group has no ladder of its own - a sum of ladders is not a ladder - so it shows the single number that
	/// answers the question a collapsed group raises. The block is only built for an agent page: in a chat
	/// catalogue there is no current rung, and a partial sum would read as a complete one.
	/// </remarks>
	/// <typeparam name="TAddon">The type of the addon the group holds.</typeparam>
	/// <typeparam name="TChange">The type of the change object of that addon.</typeparam>
	public sealed class AddonGroupFootprintBlock<TAddon, TChange> : AddonCardBlock
		where TAddon : AddonChangedBase<TAddon, TChange>
		where TChange : AddonChangeBase, new()
	{
		private readonly AddonFootprintBlock<TAddon, TChange>[] _children;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonGroupFootprintBlock{TAddon, TChange}"/> class.
		/// </summary>
		/// <param name="children">The cards of the children of the group.</param>
		public AddonGroupFootprintBlock(ImmutableList<AddonCardViewModel> children)
		{
			_children = [.. children
				.SelectMany(child => child.Elements)
				.OfType<AddonFootprintBlock<TAddon, TChange>>()];

			Content = new AddonFootprintViewModel(
				() => [new AddonFootprintEntry(AddonPromptRung.Body, _children.Sum(child => child.CurrentTokens))],
				ladder => ladder[^1].Rung,
				isGroup: true);

			Visibility = AddonCardBlockVisibility.Inline;

			foreach (var child in _children)
				child.Footprint.PropertyChanged += Child_PropertyChanged;
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			foreach (var child in _children)
				child.Footprint.PropertyChanged -= Child_PropertyChanged;

			(Content as IDisposable)?.Dispose();
		}

		private void Child_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			// Every child re-raises its own inputs; the sum only has to follow the resolved numbers.
			if (e.PropertyName is nameof(AddonFootprintViewModel.CurrentTokens))
				(Content as AddonFootprintViewModel)?.Refresh();
		}
	}
}
