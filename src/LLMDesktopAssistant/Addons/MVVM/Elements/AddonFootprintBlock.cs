using System.ComponentModel;

namespace LLMDesktopAssistant.Addons.MVVM.Elements
{
	/// <summary>
	/// The always-visible footprint strip of an addon card, and the wiring that keeps its numbers honest.
	/// </summary>
	/// <remarks>
	/// The numbers depend on four things: the addon declaration, the overrides of the card (visibility, and the
	/// injection mode of a skill), the defaults of the set and the prompt mode of the agent. The visibility part
	/// is already resolved by <see cref="IAddonCardEnabledHiddenChange"/>, which re-raises its value when the
	/// override or the default changes, so the block observes that element instead of repeating its chain; the
	/// override object and the agent context are observed directly.
	/// </remarks>
	/// <typeparam name="TAddon">The type of the addon the card is bound to.</typeparam>
	/// <typeparam name="TChange">The type of the change object of that addon.</typeparam>
	public class AddonFootprintBlock<TAddon, TChange> : AddonCardBlock
		where TAddon : AddonChangedBase<TAddon, TChange>
		where TChange : AddonChangeBase, new()
	{
		private readonly AddonCardContext<TAddon, TChange> _context;
		private readonly IAddonCardEnabledHiddenChange? _state;
		private TChange? _observedChange;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonFootprintBlock{TAddon, TChange}"/> class.
		/// </summary>
		/// <param name="context">The context of the card.</param>
		/// <param name="footprint">The strip to show.</param>
		/// <param name="state">The enabled/visibility element of the card, when the card has one.</param>
		public AddonFootprintBlock(AddonCardContext<TAddon, TChange> context,
			AddonFootprintViewModel footprint, IAddonCardEnabledHiddenChange? state)
		{
			_context = context;
			_state = state;
			Footprint = footprint;

			Content = footprint;
			Visibility = AddonCardBlockVisibility.Inline;

			_context.PropertyChanged += Context_PropertyChanged;

			if (_state is INotifyPropertyChanged stateNotifier)
				stateNotifier.PropertyChanged += Source_PropertyChanged;

			if (_context.Agent?.Context is { } agentContext)
				agentContext.PropertyChanged += Source_PropertyChanged;

			ObserveChange();
		}

		/// <summary>
		/// Gets the strip the block shows.
		/// </summary>
		public AddonFootprintViewModel Footprint { get; }

		/// <summary>
		/// Gets the estimated cost of the rung the addon currently resolves to.
		/// </summary>
		public int CurrentTokens => Footprint.CurrentTokens;

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			_context.PropertyChanged -= Context_PropertyChanged;

			if (_state is INotifyPropertyChanged stateNotifier)
				stateNotifier.PropertyChanged -= Source_PropertyChanged;

			if (_context.Agent?.Context is { } agentContext)
				agentContext.PropertyChanged -= Source_PropertyChanged;

			if (_observedChange is INotifyPropertyChanged observed)
				observed.PropertyChanged -= Source_PropertyChanged;

			Footprint.Dispose();
		}

		private void ObserveChange()
		{
			var change = _context.Change;

			if (ReferenceEquals(change, _observedChange))
				return;

			if (_observedChange is INotifyPropertyChanged previous)
				previous.PropertyChanged -= Source_PropertyChanged;

			_observedChange = change;

			if (_observedChange is INotifyPropertyChanged current)
				current.PropertyChanged += Source_PropertyChanged;

			Footprint.Refresh();
		}

		private void Context_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			// The override object is created on the first edit: the strip has to start observing it then.
			if (e.PropertyName is nameof(AddonCardContext<TAddon, TChange>.Change))
				ObserveChange();
		}

		private void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Footprint.Refresh();
	}
}
