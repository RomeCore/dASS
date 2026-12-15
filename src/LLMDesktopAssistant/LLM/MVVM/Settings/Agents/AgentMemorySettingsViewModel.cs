using System.ComponentModel;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.MVVM;
using LLMDesktopAssistant.Addons.MVVM.Elements;
using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.Agents.Memory;
using LLMDesktopAssistant.Agents.Settings;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.LLM.MVVM.Settings.Agents
{
	/// <summary>
	/// ViewModel for the per-agent memory settings: the memory enable flag, the effective memory block
	/// set selection and the available memory blocks rendered by the reusable addon list.
	/// </summary>
	[ViewModelFor(typeof(AgentMemorySettingsView))]
	public class AgentMemorySettingsViewModel : ViewModelBase
	{
		private readonly ChatSettings _chatSettings;
		private InheritanceLevelItem _selectedBlocksInheritance;

		/// <summary>
		/// Gets the underlying agent memory settings.
		/// </summary>
		public AgentMemorySettings MemorySettings { get; }

		/// <summary>
		/// Gets the addon list that renders the available memory blocks and searches over them.
		/// </summary>
		public AddonListViewModel List { get; }

		/// <summary>
		/// Gets the memory block set resolved by the current inheritance level.
		/// </summary>
		public MemoryBlockSetConfiguration EffectiveMemoryBlockset => MemorySettings.GetEffectiveMemoryBlockset(_chatSettings);

		/// <summary>
		/// Gets the visibility states the default selector offers.
		/// </summary>
		public ImmutableList<AddonCardVisibilityOption> VisibilityOptions => AddonCardVisibilityOption.Standard;

		/// <summary>
		/// Gets or sets the visibility a memory block of the set resolves to when neither the memory block nor its change
		/// declares one.
		/// </summary>
		public AddonCardVisibilityOption? DefaultVisibility
		{
			get => AddonCardVisibilityOption.Standard.First(option => option.Value == EffectiveMemoryBlockset.VisibilityByDefault);
			set
			{
				if (value is not null && EffectiveMemoryBlockset.VisibilityByDefault != value.Value)
					EffectiveMemoryBlockset.VisibilityByDefault = value.Value;
			}
		}

		/// <summary>
		/// Gets or sets the inheritance level of the memory block set.
		/// </summary>
		public InheritanceLevelItem SelectedBlocksInheritance
		{
			get => _selectedBlocksInheritance;
			set
			{
				if (SetProperty(ref _selectedBlocksInheritance, value) && value is not null)
					MemorySettings.MemoryBlocksetInheritance = value.Value;
			}
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="AgentMemorySettingsViewModel"/> class.
		/// </summary>
		public AgentMemorySettingsViewModel(IServiceProvider services, ChatAgentDescriptor agent,
			AgentMemorySettings settings, ChatSettings chatSettings)
		{
			MemorySettings = settings;
			_chatSettings = chatSettings;
			_selectedBlocksInheritance = InheritanceLevelItem.AllAgent.First(item => item.Value == settings.MemoryBlocksetInheritance);
			settings.PropertyChanged += MemorySettings_PropertyChanged;

			List = new AddonListViewModel<MemoryBlockInfo, MemoryBlockChange>(services, agent, AddonKind.MemoryBlock,
				(list, addon) => new AddonCardContext<MemoryBlockInfo, MemoryBlockChange>
				{
					Addon = addon,
					Services = services,
					Agent = agent,
					SetConfig = EffectiveMemoryBlockset,
					TagClickCommand = list.TagClickCommand,
					OnDeleted = list.Update
				})
			{
				SearchPlaceholderKey = Locale.GetKey("settings.memory.search.placeholder"),
				EmptyTextKey = Locale.GetKey("settings.memory.empty")
			};
			List.Update();
		}

		private void MemorySettings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != nameof(AgentMemorySettings.MemoryBlocksetInheritance))
				return;

			_selectedBlocksInheritance = InheritanceLevelItem.AllAgent.First(item => item.Value == MemorySettings.MemoryBlocksetInheritance);
			RaisePropertyChanged(nameof(SelectedBlocksInheritance));
			RaisePropertyChanged(nameof(EffectiveMemoryBlockset));
			List.Update();
		}

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				MemorySettings.PropertyChanged -= MemorySettings_PropertyChanged;
				List.Dispose();
			}
		}
	}
}
