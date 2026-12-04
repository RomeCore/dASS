using System.Reflection;
using System.Text;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using LLMDesktopAssistant.Utils;
using RCParsing;
using RCParsing.TokenPatterns;

namespace LLMDesktopAssistant.Controls.Text
{
	public static class InlineMarkup
	{
		private static readonly Parser _parser;
		private static readonly ImmutableDictionary<string, Color> _knownColors;

		private class InlineEscapingStrategy : EscapingStrategy
		{
			public required HashSet<char> StopChars { get; init; }

			public override bool TryEscape(string input, int position, int maxPosition,
				out int consumedLength, out string replacement)
			{
				if (position + 1 >= maxPosition || input[position] != '\\')
				{
					consumedLength = 0;
					replacement = string.Empty;
					return false;
				}

				var escapedChar = input[position + 1];
				consumedLength = 2;
				replacement = escapedChar.ToString();
				return true;
			}

			public override bool TryStop(string input, int position, int maxPosition, out int consumedLength)
			{
				if (position >= maxPosition)
				{
					consumedLength = 0;
					return false;
				}

				bool result = StopChars.Contains(input[position]);
				consumedLength = result ? 1 : 0;
				return result;
			}
		}

		static InlineMarkup()
		{
			var builder = new ParserBuilder();

			builder.CreateToken("text")
				.EscapedText(new InlineEscapingStrategy { StopChars = ['*', '`', '<', '>', '\\'] }, allowsEmpty: false)
				.Transform(v => new Run(v.GetIntermediateValue<string>()));

			builder.CreateToken("text_code")
				.EscapedText(new InlineEscapingStrategy { StopChars = ['`'] }, allowsEmpty: true)
				.Transform(v => new Run(v.GetIntermediateValue<string>()));

			builder.CreateToken("italic_safe_asterisk")
				.Choice(
					b => b.NegativeLookahead(b => b.Literal("**")),
					b => b.PositiveLookahead(b => b.Literal("***"))
				)
				.Literal('*');

			builder.CreateRule("italic")
				.Literal('*')
				.Rule("italic_inlines")
				.Choice(
					b => b.Literal('*'),
					b => b.Rule("inlines"),
					b => b.Empty()
				)
				.Transform(v => CreateItalic(Concat(v[1].GetValue<InlineCollection>(), v[2].TryGetValue<InlineCollection>())));

			builder.CreateRule("italic_safe")
				.Token("italic_safe_asterisk")
				.Rule("italic_inlines")
				.Choice(
					b => b.Token("italic_safe_asterisk"),
					b => b.Rule("inlines"),
					b => b.Empty()
				)
				.Transform(v => CreateItalic(Concat(v[1].GetValue<InlineCollection>(), v[2].TryGetValue<InlineCollection>())));

			builder.CreateRule("bold")
				.Literal("**")
				.Rule("bold_inlines")
				.Choice(
					b => b.Literal("**"),
					b => b.Rule("inlines"),
					b => b.Empty()
				)
				.Transform(v => CreateBold(Concat(v[1].GetValue<InlineCollection>(), v[2].TryGetValue<InlineCollection>())));

			builder.CreateRule("code")
				.Literal('`')
				.Token("text_code")
				.Optional(b => b.Literal('`'))
				.Transform(v => CreateCode([v[1].GetValue<Run>()]));

			builder.CreateRule("color")
				.Literal('<')
				.TextUntil(':')
				.Optional(b => b.Literal(':'))
				.Rule("inlines")
				.Choice(
					b => b.Literal('>'),
					b => b.Rule("inlines"),
					b => b.Empty()
				)
				.Transform(v => CreateColor(v[1].GetValue<string>(), Concat(v[3].GetValue<InlineCollection>(), v[4].TryGetValue<InlineCollection>())));

			static object? InlinesFactory(ParsedRuleResultBase v)
			{
				var collection = new InlineCollection();
				foreach (var item in v)
					collection.Add(item.GetValue<Inline>());
				return collection;
			}

			builder.CreateRule("italic_inlines")
				.ZeroOrMore(b => b.Choice(
					b => b.Rule("code"),
					b => b.Rule("color"),
					b => b.Rule("text")
				))
				.Transform(InlinesFactory);

			builder.CreateRule("bold_inlines")
				.ZeroOrMore(b => b.Choice(
					b => b.Rule("italic_safe"),
					b => b.Rule("code"),
					b => b.Rule("color"),
					b => b.Rule("text")
				))
				.Transform(InlinesFactory);

			builder.CreateMainRule("inlines")
				.ZeroOrMore(b => b.Choice(
					b => b.Rule("bold"),
					b => b.Rule("italic"),
					b => b.Rule("code"),
					b => b.Rule("color"),
					b => b.Rule("text")
				))
				.Transform(InlinesFactory);

			_parser = builder.Build();

			_knownColors = typeof(Colors)
				.GetProperties(BindingFlags.Static | BindingFlags.Public)
				.Where(p => p.PropertyType == typeof(Color))
				.ToImmutableDictionary(p => p.Name, p => (Color)p.GetValue(null)!, IdentifierIgnoreCaseComparer.Instance);
		}

		private static InlineCollection Concat(InlineCollection inlines, InlineCollection? other)
		{
			if (other == null)
				return inlines;
			return [.. inlines, .. other];
		}

		private static Span CreateItalic(InlineCollection inlines)
		{
			var span = new Span { FontStyle = FontStyle.Italic };
			AppendInlines(span, inlines);
			return span;
		}

		private static Span CreateBold(InlineCollection inlines)
		{
			var span = new Span { FontWeight = FontWeight.Bold };
			AppendInlines(span, inlines);
			return span;
		}

		private static Span CreateCode(InlineCollection inlines)
		{
			var span = new Span();
			span.Classes.Add("code");
			AppendInlines(span, inlines);
			return span;
		}

		/// <summary>
		/// Creates the span of a `<name:...>` fragment: a literal colour when the name parses as one, and
		/// otherwise a span wearing the name as a style class.
		/// </summary>
		/// <remarks>
		/// The class fallback is what lets theme roles be written in the same syntax: `<success:text>` turns
		/// into `Span.success`, which a style in `Styles/Custom/Text.axaml` colours by role. A name that matches
		/// nothing stays an unstyled span instead of failing the whole fragment.
		/// </remarks>
		private static Span CreateColor(string color, InlineCollection inlines)
		{
			var span = new Span();
			if (_knownColors.TryGetValue(color, out var parsedColor) || Color.TryParse(color, out parsedColor))
				span.Foreground = new ImmutableSolidColorBrush(parsedColor);
			else
				span.Classes.Add(color);

			AppendInlines(span, inlines);
			return span;
		}

		private static void AppendInlines(Span span, InlineCollection inlines)
		{
			foreach (var inline in inlines)
				span.Inlines.Add(inline);
		}

		public static InlineCollection Parse(string input)
		{
			return _parser.Parse<InlineCollection>(input);
		}

		public static string Escape(string input)
		{
			var sb = new StringBuilder();
			var span = input.AsSpan();
			for (var i = 0; i < span.Length; i++)
			{
				char c = span[i];
				if (c is '*' or '`' or '<' or '>' or '\\')
					sb.Append('\\');
				sb.Append(c);
			}
			return sb.ToString();
		}
	}
}
