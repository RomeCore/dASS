using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Services;

namespace LLMDesktopAssistant.Addons.Use
{
	/// <summary>
	/// The service behind <c>addon-use</c>: collects the candidates from every registered use provider,
	/// resolves the requested addon name and routes the use to the provider of the resolved kind.
	/// </summary>
	public interface IAddonUseService
	{
		/// <summary>
		/// Resolves the addon name in the specified context.
		/// </summary>
		AddonUseTarget? Resolve(AddonUseContext context, string name, out string? error);

		/// <summary>
		/// Uses the resolved target.
		/// </summary>
		Task<AddonUseOutcome> UseAsync(AddonUseContext context, AddonUseTarget target,
			CancellationToken cancellationToken = default);
	}

	/// <summary>
	/// Default implementation of <see cref="IAddonUseService"/>.
	/// </summary>
	[Service(typeof(IAddonUseService))]
	public class AddonUseService : IAddonUseService
	{
		private readonly IAddonUseProvider[] _providers;
		private readonly AddonUseProviderRegistration[] _registrations;

		/// <summary>
		/// Initializes a new instance of the <see cref="AddonUseService"/> class.
		/// </summary>
		public AddonUseService(IEnumerable<IAddonUseProvider> providers, IEnumerable<IAddonTypeDescriptor> typeDescriptors)
		{
			_providers = [.. providers];
			var qualifierByKind = typeDescriptors
				.GroupBy(d => d.Kind)
				.ToDictionary(g => g.Key, g => g.First().Type);

			_registrations = [.. _providers.Select(provider => new AddonUseProviderRegistration(provider,
				qualifierByKind.TryGetValue(provider.Kind, out var qualifier)
					? qualifier
					: provider.Kind.ToString().ToLowerInvariant()))];
		}

		/// <inheritdoc/>
		public AddonUseTarget? Resolve(AddonUseContext context, string name, out string? error)
		{
			var entries = _providers.SelectMany(provider => provider.GetCandidates(context)).ToList();
			return AddonUseResolver.Resolve(name, entries, _registrations, out error);
		}

		/// <inheritdoc/>
		public Task<AddonUseOutcome> UseAsync(AddonUseContext context, AddonUseTarget target,
			CancellationToken cancellationToken = default) =>
			target.Candidate.Provider.UseAsync(context, target.Candidate, cancellationToken);
	}
}
