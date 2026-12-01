using System.ComponentModel;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.LLM.MVVM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools.Execution.Domain;
using Material.Icons;

namespace LLMDesktopAssistant.Tools.MVVM.Elements
{
	/// <summary>
	/// The collapsible block of a tool card that edits the tool's advisor override: mode, delays and
	/// prompt on top of the toolset defaults.
	/// </summary>
	public class AddonCardToolAdvisorBlock : AddonCardBlockChange
	{
		private readonly AddonCardContext<ToolInfo, ToolChange> _context;

		private ToolChange? _subscribedChange;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonCardToolAdvisorBlock"/> class.
		/// </summary>
		/// <param name="context">The addon, its change set and the page that owns the card.</param>
		public AddonCardToolAdvisorBlock(AddonCardContext<ToolInfo, ToolChange> context)
		{
			ArgumentNullException.ThrowIfNull(context);

			_context = context;

			Title = Locale.GetKey("tool.advisor");
			Visibility = AddonCardBlockVisibility.Collapsible;
			ToggleIcon = MaterialIconKind.Robot;
			Content = new AddonCardToolAdvisorViewModel(this);

			_context.PropertyChanged += Context_PropertyChanged;
			SubscribeChange();
			SyncIsChanged();
		}

		/// <summary>
		/// Gets the tool's advisor override, or <see langword="null"/> when the toolset defaults apply.
		/// </summary>
		public ToolAdvisorConfig? Advisor => _context.Change?.Advisor;

		/// <summary>
		/// Gets the override, creating the change entry and the override object on first edit.
		/// </summary>
		/// <returns>The writable override.</returns>
		public ToolAdvisorConfig EnsureAdvisor() =>
			_context.EnsureChange().Advisor ??= new ToolAdvisorConfig();

		/// <summary>
		/// Re-reads whether the card has an override to reset.
		/// </summary>
		public void RefreshChanged() => IsChanged = Advisor is not null;

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				(Content as IDisposable)?.Dispose();

				_context.PropertyChanged -= Context_PropertyChanged;

				if (_subscribedChange is not null)
					_subscribedChange.PropertyChanged -= Change_PropertyChanged;
			}
		}

		/// <inheritdoc/>
		protected override void ResetCore()
		{
			base.ResetCore();

			if (_context.Change is { } change)
				change.Advisor = null;

			(Content as AddonCardToolAdvisorViewModel)?.Refresh();
			SyncIsChanged();
		}

		private void SubscribeChange()
		{
			if (ReferenceEquals(_subscribedChange, _context.Change))
				return;

			if (_subscribedChange is not null)
				_subscribedChange.PropertyChanged -= Change_PropertyChanged;

			_subscribedChange = _context.Change;

			if (_subscribedChange is not null)
				_subscribedChange.PropertyChanged += Change_PropertyChanged;
		}

		private void Context_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is not nameof(AddonCardContext<,>.Change))
				return;

			SubscribeChange();
			(Content as AddonCardToolAdvisorViewModel)?.Refresh();
			SyncIsChanged();
		}

		private void Change_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName is nameof(ToolChange.Advisor))
			{
				(Content as AddonCardToolAdvisorViewModel)?.Refresh();
				SyncIsChanged();
			}
		}

		private void SyncIsChanged() => IsChanged = Advisor is not null;
	}
}
