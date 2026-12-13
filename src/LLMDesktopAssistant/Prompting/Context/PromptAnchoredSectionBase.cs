using LLMDesktopAssistant.Agents;
using LLMDesktopAssistant.LLM.Services.Prompting;
using LLMDesktopAssistant.Prompting.Footprints;

namespace LLMDesktopAssistant.Prompting.Context
{
	/// <summary>
	/// Base class for prompt sections: delegates all work to the four typed services:
	/// state provider, state renderer, delta provider and delta renderer.
	/// </summary>
	public abstract class PromptAnchoredSectionBase<TState, TDelta> : IPromptAnchoredSectionProvider, IPromptSectionAccountant
		where TState : PromptSectionStateBase
		where TDelta : PromptSectionDeltaBase
	{
		private readonly IPromptSectionStateProvider<TState> _stateProvider;
		private readonly IPromptSectionStateRenderer<TState> _stateRenderer;
		private readonly IPromptSectionDeltaProvider<TState, TDelta> _deltaProvider;
		private readonly IPromptSectionDeltaRenderer<TDelta> _deltaRenderer;
		private readonly IPromptSectionFootprintProvider<TState>? _footprintProvider;

		protected PromptAnchoredSectionBase(IServiceProvider services)
		{
			_stateProvider = services.GetRequiredService<IPromptSectionStateProvider<TState>>();
			_stateRenderer = services.GetRequiredService<IPromptSectionStateRenderer<TState>>();
			_deltaProvider = services.GetRequiredService<IPromptSectionDeltaProvider<TState, TDelta>>();
			_deltaRenderer = services.GetRequiredService<IPromptSectionDeltaRenderer<TDelta>>();
			_footprintProvider = services.GetService<IPromptSectionFootprintProvider<TState>>();
		}

		public abstract string Discriminator { get; }

		/// <inheritdoc/>
		public async Task<PromptSectionStateBase?> CaptureStateAsync(ChatAgentDescriptor agent,
			CancellationToken cancellationToken = default)
			=> await _stateProvider.CaptureStateAsync(agent, cancellationToken);

		/// <inheritdoc/>
		public SystemPromptSnapshot RenderState(PromptSectionStateBase state) => _stateRenderer.Render((TState)state);

		/// <inheritdoc/>
		public string RenderDelta(PromptSectionDeltaBase delta) => _deltaRenderer.Render((TDelta)delta);

		/// <inheritdoc/>
		public PromptSectionFootprint Account(PromptSectionStateBase state)
		{
			if (_footprintProvider is not null)
				return _footprintProvider.Account((TState)state);

			return PromptSectionFootprint.OfText(_stateRenderer.Render((TState)state).Text);
		}

		/// <inheritdoc/>
		public async Task<PromptSectionDeltaBase?> CalculateDeltaAsync(PromptSectionStateBase? anchorState,
			IEnumerable<PromptSectionDeltaBase> existingDeltas, PromptContextExecutionContext context,
			CancellationToken cancellationToken = default)
			=> await _deltaProvider.CalculateDeltaAsync((TState?)anchorState, existingDeltas.Cast<TDelta>(), context,
				cancellationToken);
	}
}
