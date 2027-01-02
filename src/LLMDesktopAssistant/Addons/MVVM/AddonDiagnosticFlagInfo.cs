using LLMDesktopAssistant.Localization;
using Material.Icons;

namespace LLMDesktopAssistant.Addons.MVVM;

/// <summary>
/// Represents a single <see cref="AddonDiagnosticCode"/> flag for display in the UI.
/// Contains icon, color, and localized tooltip.
/// </summary>
public class AddonDiagnosticFlagInfo
{
	/// <summary>
	/// The <see cref="AddonDiagnosticCode"/> flag.
	/// </summary>
	public AddonDiagnosticCode Flag { get; }

	/// <summary>
	/// The reactive display name of the flag.
	/// </summary>
	public LocaleKeyBase DisplayName { get; }

	/// <summary>
	/// The reactive description of the flag, or <see langword="null"/> when the flag has none.
	/// </summary>
	public LocaleKeyBase? Description { get; }

	/// <summary>
	/// Icon to display for this flag.
	/// </summary>
	public VisualIconKind Icon { get; }

	/// <summary>
	/// The severity the chip of this flag is painted with.
	/// </summary>
	public AddonCardChipSeverity Severity { get; }

	public AddonDiagnosticFlagInfo(AddonDiagnosticCode flag, LocaleKeyBase displayName, LocaleKeyBase? description,
		VisualIconKind icon, AddonCardChipSeverity severity)
	{
		Flag = flag;
		DisplayName = displayName;
		Description = description;
		Icon = icon;
		Severity = severity;
	}

	/// <summary>
	/// Creates a <see cref="AddonDiagnosticFlagInfo"/> for a given <see cref="AddonDiagnosticCode"/> flag.
	/// </summary>
	public static AddonDiagnosticFlagInfo Create(AddonDiagnosticCode flag)
	{
		var key = $"addon.diagnostic.{flag.ToString().ToLowerInvariant()}";

		// Both texts stay keys instead of strings: the card keeps them for as long as it lives, so a string
		// would freeze the language the card happened to be built in. A flag without an entry falls back to
		// its own name, so the chip is never blank.
		LocaleKeyBase displayName = Locale.TryGet(key) is null
			? Locale.GetConstKey(flag.ToString())
			: Locale.GetKey(key);
		LocaleKeyBase? description = Locale.TryGet($"{key}.hint") is null
			? null
			: Locale.GetKey($"{key}.hint");

		return new AddonDiagnosticFlagInfo(flag, displayName, description, GetIcon(flag), GetSeverity(flag));
	}

	/// <summary>
	/// Creates a list of <see cref="AddonDiagnosticFlagInfo"/> for a set of diagnostic flags.
	/// </summary>
	public static ImmutableList<AddonDiagnosticFlagInfo> CreateForFlags(AddonDiagnosticCode codes)
	{
		var result = ImmutableList.CreateBuilder<AddonDiagnosticFlagInfo>();
		foreach (var flag in Enum.GetValues<AddonDiagnosticCode>())
		{
			if (flag is not AddonDiagnosticCode.None && codes.HasFlag(flag))
				result.Add(Create(flag));
		}
		return result.ToImmutableList();
	}

	/// <summary>
	/// Creates a list of <see cref="AddonDiagnosticFlagInfo"/> from an <see cref="AddonDiagnostic"/>.
	/// </summary>
	/// <remarks>
	/// The free-form messages and the exception texts are not chips: they are spelled out by the diagnostic
	/// details block of the card. A diagnostic that has nothing but those still gets the generic parse error
	/// chip, since an addon with problems must not look clean in the list.
	/// </remarks>
	public static ImmutableList<AddonDiagnosticFlagInfo> CreateFromDiagnostic(AddonDiagnostic? diagnostic)
	{
		if (diagnostic is null)
			return [];

		var flags = CreateForFlags(diagnostic.Codes);

		if (flags.Count == 0 && (diagnostic.Messages.Count > 0 || diagnostic.Exceptions.Count > 0))
			flags = flags.Add(Create(AddonDiagnosticCode.GeneralParsingError));

		return flags;
	}

	private static VisualIconKind GetIcon(AddonDiagnosticCode flag) => flag switch
	{
		AddonDiagnosticCode.None => MaterialIconKind.CheckCircle,

		// Structure issues
		AddonDiagnosticCode.MissingFrontmatter => MaterialIconKind.CodeJson,
		AddonDiagnosticCode.MissingName => MaterialIconKind.CardText,
		AddonDiagnosticCode.MissingDescription => MaterialIconKind.CardText,
		AddonDiagnosticCode.MissingFrontmatterName => MaterialIconKind.CardText,
		AddonDiagnosticCode.MissingFrontmatterDescription => MaterialIconKind.CardText,
		AddonDiagnosticCode.MissingFile => MaterialIconKind.FileQuestion,

		// Format issues
		AddonDiagnosticCode.FrontmatterParsingError => MaterialIconKind.CodeBraces,
		AddonDiagnosticCode.FrontmatterDecodingError => MaterialIconKind.CodeBraces,
		AddonDiagnosticCode.NameFormatError => MaterialIconKind.FormatLetterCase,
		AddonDiagnosticCode.NameFSMismatch => MaterialIconKind.FolderAlert,

		// Errors
		AddonDiagnosticCode.FileAccessError => MaterialIconKind.FileLock,
		AddonDiagnosticCode.GeneralParsingError => MaterialIconKind.AlertCircle,

		_ => MaterialIconKind.HelpCircle
	};

	/// <summary>
	/// Maps a flag onto the severity of its chip: the flags that make the addon unusable are errors,
	/// everything else stays a warning over the working addon.
	/// </summary>
	private static AddonCardChipSeverity GetSeverity(AddonDiagnosticCode flag) => flag switch
	{
		AddonDiagnosticCode.MissingFile => AddonCardChipSeverity.Error,
		AddonDiagnosticCode.FileAccessError => AddonCardChipSeverity.Error,
		AddonDiagnosticCode.GeneralParsingError => AddonCardChipSeverity.Error,
		_ => AddonCardChipSeverity.Warning
	};
}