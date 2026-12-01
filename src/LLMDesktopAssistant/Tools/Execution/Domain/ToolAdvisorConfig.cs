namespace LLMDesktopAssistant.Tools.Execution.Domain
{
	/// <summary>
	/// How much the agentic advisor is allowed to decide for a tool.
	/// </summary>
	public enum AdvisorMode
	{
		/// <summary>
		/// The advisor never runs on its own; the user asks it from the confirmation panel.
		/// </summary>
		Manual,

		/// <summary>
		/// The advisor analyses the call and advises the user, who still decides.
		/// </summary>
		Assistant,

		/// <summary>
		/// The advisor decides on its own unless it lacks context; then it escalates to the user.
		/// </summary>
		Worker
	}

	/// <summary>
	/// The advisor defaults of one toolset: mode, delays and the prompt every tool starts from.
	/// </summary>
	/// <remarks>
	/// Reactive on purpose: it lives inside the toolset settings, so the change tracker has to see an edit
	/// anywhere inside it to persist it.
	/// </remarks>
	public sealed class ToolsetAdvisorConfig : NotifyPropertyChanged
	{
		/// <summary>
		/// The mode tools use unless they override it.
		/// </summary>
		public AdvisorMode Mode
		{
			get;
			set => SetProperty(ref field, value);
		} = AdvisorMode.Manual;

		/// <summary>
		/// How long the advisor waits before it starts analysing, so a user who is about to answer does
		/// not spend a model call.
		/// </summary>
		public TimeSpan LeadDelay
		{
			get;
			set => SetProperty(ref field, value);
		} = TimeSpan.Zero;

		/// <summary>
		/// How long an automatic verdict waits before it is applied, so the user can still decide first.
		/// A verdict the user asked for by hand is applied at once, because that request was the decision.
		/// </summary>
		public TimeSpan SettleDelay
		{
			get;
			set => SetProperty(ref field, value);
		} = TimeSpan.FromSeconds(2);

		/// <summary>
		/// The prompt every tool appends its own instructions to, or <see langword="null"/>.
		/// </summary>
		public string? ExtraPrompt
		{
			get;
			set => SetProperty(ref field, value);
		}
	}

	/// <summary>
	/// The advisor configuration of one tool: what the user overrides for this tool on top of the toolset
	/// defaults.
	/// </summary>
	/// <remarks>
	/// <see cref="Mode"/> is nullable on purpose: <see langword="null"/> means "use the toolset default",
	/// which is exactly what the "Default" entry of the mode combo selects. Reactive, like the toolset
	/// layer: the per-tool entry is stored in the same settings object.
	/// </remarks>
	public sealed class ToolAdvisorConfig : NotifyPropertyChanged
	{
		/// <summary>
		/// The mode this tool uses, or <see langword="null"/> to inherit the toolset's.
		/// </summary>
		public AdvisorMode? Mode
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The delay before the advisor starts, or <see langword="null"/> to inherit the toolset's.
		/// </summary>
		public TimeSpan? LeadDelay
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The delay before an automatic verdict is applied, or <see langword="null"/> to inherit the
		/// toolset's.
		/// </summary>
		public TimeSpan? SettleDelay
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// The instructions for this tool, or <see langword="null"/>.
		/// </summary>
		public string? ExtraPrompt
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// When <see langword="true"/>, <see cref="LeadDelay"/> and <see cref="SettleDelay"/> replace the
		/// toolset's instead of inheriting them.
		/// </summary>
		public bool OverrideDelays
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// When <see langword="true"/>, <see cref="ExtraPrompt"/> replaces the toolset prompt; otherwise it
		/// is appended to it.
		/// </summary>
		public bool OverridePrompt
		{
			get;
			set => SetProperty(ref field, value);
		}

		/// <summary>
		/// Resolves the effective configuration from the two layers: the toolset defaults and the per-tool
		/// override.
		/// </summary>
		/// <param name="toolset">The toolset defaults.</param>
		/// <param name="perTool">The per-tool override, or <see langword="null"/>.</param>
		/// <returns>The effective configuration.</returns>
		public static ToolAdvisorConfig Resolve(ToolsetAdvisorConfig toolset, ToolAdvisorConfig? perTool)
		{
			var useOwnDelays = perTool is { OverrideDelays: true };

			return new ToolAdvisorConfig
			{
				Mode = perTool?.Mode ?? toolset.Mode,
				LeadDelay = useOwnDelays ? perTool!.LeadDelay ?? TimeSpan.Zero : toolset.LeadDelay,
				SettleDelay = useOwnDelays ? perTool!.SettleDelay ?? TimeSpan.Zero : toolset.SettleDelay,
				ExtraPrompt = perTool is { OverridePrompt: true }
					? perTool.ExtraPrompt
					: Join(toolset.ExtraPrompt, perTool?.ExtraPrompt)
			};
		}

		/// <summary>
		/// Joins two prompt fragments, skipping the empty ones.
		/// </summary>
		/// <param name="first">The first fragment, or <see langword="null"/>.</param>
		/// <param name="second">The second fragment, or <see langword="null"/>.</param>
		/// <returns>The joined prompt, or <see langword="null"/> when both are empty.</returns>
		private static string? Join(string? first, string? second)
		{
			var parts = new[] { first, second }
				.Where(part => !string.IsNullOrWhiteSpace(part))
				.Select(part => part!.Trim())
				.ToArray();

			return parts.Length == 0 ? null : string.Join(Environment.NewLine, parts);
		}
	}
}
