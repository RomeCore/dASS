using System.Text;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Text;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.MVVM.Debug
{
	/// <summary>
	/// One catalogue row: the construct it exercises, the markup source and what the parser produced from it.
	/// </summary>
	public sealed class InlineMarkupSample
	{
		/// <summary>
		/// Gets the human-readable name of the construct.
		/// </summary>
		public string Name { get; }

		/// <summary>
		/// Gets the markup source of the sample.
		/// </summary>
		public string Markup { get; }

		/// <summary>
		/// Gets the markup handed to the preview control, or an empty string when the parser rejected the source.
		/// </summary>
		public string RenderedMarkup { get; } = string.Empty;

		/// <summary>
		/// Gets the inline tree the parser produced, empty when the parse failed.
		/// </summary>
		public string Tree { get; } = string.Empty;

		/// <summary>
		/// Gets the parser error message, or <see langword="null"/> when the sample parsed.
		/// </summary>
		public string? Error { get; }

		/// <summary>
		/// Gets a value indicating whether the parser rejected the sample.
		/// </summary>
		public bool HasError => Error is not null;

		/// <summary>
		/// Parses the sample once so the catalogue can be rendered without rethrowing on every repaint.
		/// </summary>
		/// <param name="name">The human-readable name of the construct.</param>
		/// <param name="markup">The markup source of the sample.</param>
		public InlineMarkupSample(string name, string markup)
		{
			Name = name;
			Markup = markup;

			try
			{
				Tree = InlineMarkupDebugPageViewModel.DescribeMarkup(markup);
				RenderedMarkup = markup;
			}
			catch (Exception ex)
			{
				Error = ex.Message;
			}
		}
	}

	/// <summary>
	/// The inline markup gallery: an editable playground with a live preview and the produced inline tree, plus a
	/// catalogue that covers every construct the grammar knows, including the ones it rejects.
	/// </summary>
	/// <remarks>
	/// The preview binds a parse-validated string, never the raw source: <see cref="InlineMarkupTextBlock"/> parses
	/// inside a property-changed handler, where a malformed source would surface as an exception on the UI thread.
	/// A failed parse keeps the last good preview and reports the message instead.
	/// </remarks>
	[ViewModelFor(typeof(InlineMarkupDebugPageView))]
	public class InlineMarkupDebugPageViewModel : ViewModelBase
	{
		/// <summary>
		/// Gets the sample the playground starts from, touching every construct once.
		/// </summary>
		public const string DefaultSample = """
			**Bold** and *italic*, `code` and <DodgerBlue:a named colour>.

			Try \*escaping\* or <#FF8800:a hex colour>.
			""";

		private static readonly (string Name, string Markup)[] catalogue =
		[
			("Plain text", "Just plain text with no markup at all."),
			("Bold", "This is **bold** text."),
			("Italic", "This is *italic* text."),
			("Bold italic", "This is ***bold italic*** text."),
			("Inline code", "Run `dotnet build` to compile."),
			("Code is literal", "`a * b ** c` keeps its asterisks."),
			("Named colour", "<Red:fired clay> and <DodgerBlue:sky>."),
			("Hex colour", "<#FF8800:orange> and <#8000FF00:translucent green>."),
			("Unknown colour", "<NotAColor:inherits the surrounding colour>."),
			("Nested", "**bold with *italic* and `code` inside**"),
			("Escaped markers", """\*not italic\*, \`not code\`, \<not a colour:written literally>"""),
			("Unclosed bold", "**this never closes"),
			("Unclosed italic", "*this never closes"),
			("Unclosed code", "`this never closes"),
			("Unclosed colour", "<Red:this never closes"),
			("Empty", ""),
			("Markup only", "**** `` <Red:>"),
			("Multiline", "one **bold** line\nthe next *italic* line"),
		];

		/// <summary>
		/// Gets the catalogue rows, parsed once at construction.
		/// </summary>
		public RangeObservableCollection<InlineMarkupSample> Samples { get; } = [];

		/// <summary>
		/// Initializes a new instance of the <see cref="InlineMarkupDebugPageViewModel"/> class.
		/// </summary>
		public InlineMarkupDebugPageViewModel()
		{
			ResetCommand = new RelayCommand(() => Source = DefaultSample);
			EscapeCommand = new RelayCommand(() => Source = InlineMarkup.Escape(Source));

			foreach (var (name, markup) in catalogue)
				Samples.Add(new InlineMarkupSample(name, markup));

			Source = DefaultSample;
		}

		/// <summary>
		/// Gets or sets the editable markup source.
		/// </summary>
		public string Source
		{
			get => field;
			set
			{
				if (SetProperty(ref field, value))
					Reparse();
			}
		} = string.Empty;

		/// <summary>
		/// Gets the parse-validated markup the preview control renders.
		/// </summary>
		public string PreviewMarkup
		{
			get => field;
			private set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets the inline tree of the current source.
		/// </summary>
		public string Tree
		{
			get => field;
			private set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// Gets the parser error message for the current source, empty when it parsed.
		/// </summary>
		public string Error
		{
			get => field;
			private set
			{
				if (SetProperty(ref field, value))
					RaisePropertyChanged(nameof(HasError));
			}
		} = string.Empty;

		/// <summary>
		/// Gets a value indicating whether the current source failed to parse.
		/// </summary>
		public bool HasError => Error.Length > 0;

		private InlineMarkupSample? _selectedSample;

		/// <summary>
		/// Gets or sets the catalogue row loaded into the playground.
		/// </summary>
		public InlineMarkupSample? SelectedSample
		{
			get => _selectedSample;
			set
			{
				if (SetProperty(ref _selectedSample, value) && value is not null)
					Source = value.Markup;
			}
		}

		/// <summary>
		/// Gets the command that restores <see cref="DefaultSample"/>.
		/// </summary>
		public IRelayCommand ResetCommand { get; }

		/// <summary>
		/// Gets the command that replaces the source with its <see cref="InlineMarkup.Escape"/> form.
		/// </summary>
		public IRelayCommand EscapeCommand { get; }

		/// <summary>
		/// Parses the markup and renders the produced inline tree as indented text.
		/// </summary>
		/// <param name="markup">The markup to parse.</param>
		/// <returns>The indented tree, or <c>(empty)</c> when nothing was produced.</returns>
		public static string DescribeMarkup(string markup)
		{
			var builder = new StringBuilder();
			Describe(InlineMarkup.Parse(markup), 0, builder);
			return builder.Length == 0 ? "(empty)" : builder.ToString().TrimEnd();
		}

		private void Reparse()
		{
			try
			{
				Tree = DescribeMarkup(Source);
				PreviewMarkup = Source;
				Error = string.Empty;
			}
			catch (Exception ex)
			{
				Error = ex.Message;
			}
		}

		private static void Describe(InlineCollection inlines, int depth, StringBuilder builder)
		{
			foreach (var inline in inlines)
			{
				builder.Append(' ', depth * 2);

				switch (inline)
				{
					case Run run:
						builder.Append("Run ").Append(Quote(run.Text)).AppendLine();
						break;
					case Span span:
						builder.Append("Span").Append(DescribeSpan(span)).AppendLine();
						Describe(span.Inlines, depth + 1, builder);
						break;
					default:
						builder.AppendLine(inline.GetType().Name);
						break;
				}
			}
		}

		private static string DescribeSpan(Span span)
		{
			var parts = new List<string>();

			if (span.FontWeight != FontWeight.Normal)
				parts.Add("weight=" + span.FontWeight);
			if (span.FontStyle != FontStyle.Normal)
				parts.Add("style=" + span.FontStyle);
			if (span.IsSet(TextElement.ForegroundProperty))
				parts.Add("foreground=" + DescribeBrush(span.Foreground));
			if (span.IsSet(TextElement.BackgroundProperty))
				parts.Add("background=" + DescribeBrush(span.Background));
			if (span.Classes.Count > 0)
				parts.Add("classes=[" + string.Join(", ", span.Classes) + "]");

			return parts.Count == 0 ? string.Empty : " (" + string.Join(", ", parts) + ")";
		}

		private static string DescribeBrush(IBrush? brush)
		{
			return brush switch
			{
				ISolidColorBrush solid => $"#{solid.Color.A:X2}{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}",
				null => "null",
				_ => brush.ToString() ?? brush.GetType().Name
			};
		}

		/// <summary>
		/// Quotes a run's text and makes the invisible characters visible, so the tree shows what the parser kept.
		/// </summary>
		private static string Quote(string? text)
		{
			if (string.IsNullOrEmpty(text))
				return "\"\"";

			return "\"" + text
				.Replace("\\", "\\\\")
				.Replace("\r", "\\r")
				.Replace("\n", "\\n")
				.Replace("\t", "\\t")
				.Replace("\"", "\\\"") + "\"";
		}
	}
}
