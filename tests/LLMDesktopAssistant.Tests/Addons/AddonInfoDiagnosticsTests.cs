using System.Text;
using LLMDesktopAssistant.Addons;
using LLMDesktopAssistant.Addons.Search;
using LLMDesktopAssistant.Agents;

namespace LLMDesktopAssistant.Tests.Addons
{
	public class AddonInfoDiagnosticsTests
	{
		private sealed class TestAddon : AddonBase<TestAddon>
		{
		}

		private sealed class FakeCollector(AddonSet<TestAddon> available) : IAddonSetCollector<TestAddon>
		{
			public AddonSet<TestAddon> GetAvailableAddons() => available;

			public AddonSet<TestAddon> GetAddonsForChat() => available;

			public AddonSet<TestAddon> GetAddonsForAgent(ChatAgentDescriptor agent) => available;
		}

		private sealed class TestProvider(IAddonSetCollector<TestAddon> collector, params TestAddon[] effective)
			: AddonAgenticSearchProvider<TestAddon>(collector, null!)
		{
			public override AddonKind Kind => AddonKind.Tool;

			public override string Title => "Tools";

			public override string UsageHint => "hint";

			protected override IEnumerable<TestAddon> GetCandidates(ChatAgentDescriptor? agent) => effective;

			protected override void AppendAddon(StringBuilder builder, TestAddon addon, AddonSearchDetailLevel level)
				=> builder.Append("- `").Append(addon.Name).Append("`  - ").Append(addon.Description);
		}

		private static TestAddon CreateAddon(string name, AddonDiagnostic? diagnostic = null)
		{
			var addon = new TestAddon
			{
				Name = name,
				Description = "Test description"
			};
			addon.Diagnostic = diagnostic;
			return addon;
		}

		private static AddonDiagnostic CreateDiagnostic(bool isFatal, AddonDiagnosticCode codes, params string[] messages)
			=> new()
			{
				IsFatal = isFatal,
				Codes = codes,
				Messages = [.. messages]
			};

		[Fact]
		public void Info_Found_ReturnsBodyAndDiagnostic()
		{
			var diagnostic = CreateDiagnostic(false, AddonDiagnosticCode.MissingDescription, "Description is missing.");
			var addon = CreateAddon("test-addon", diagnostic);
			var provider = new TestProvider(new FakeCollector(new AddonSet<TestAddon>([addon])), addon);

			var result = provider.Info("test-addon", null);

			Assert.Equal(AddonInfoState.Found, result.State);
			Assert.Contains("`test-addon`", result.Body);
			Assert.Same(diagnostic, result.Diagnostic);
		}

		[Fact]
		public void Info_Fatal_ReturnsFatalWithDiagnostic()
		{
			var diagnostic = CreateDiagnostic(true, AddonDiagnosticCode.GeneralParsingError, "Parsing failed.");
			var addon = CreateAddon("broken-addon", diagnostic);
			var provider = new TestProvider(new FakeCollector(new AddonSet<TestAddon>([addon])));

			var result = provider.Info("broken-addon", null);

			Assert.Equal(AddonInfoState.Fatal, result.State);
			Assert.Null(result.Body);
			Assert.Same(diagnostic, result.Diagnostic);
		}

		[Fact]
		public void Info_Disabled_ReturnsDisabledWithDiagnostic()
		{
			var diagnostic = CreateDiagnostic(false, AddonDiagnosticCode.InvalidParameterSchema, "Bad schema.");
			var addon = CreateAddon("disabled-addon", diagnostic);
			var provider = new TestProvider(new FakeCollector(new AddonSet<TestAddon>([addon])));

			var result = provider.Info("disabled-addon", null);

			Assert.Equal(AddonInfoState.Disabled, result.State);
			Assert.Null(result.Body);
			Assert.Same(diagnostic, result.Diagnostic);
		}

		[Fact]
		public void Info_Missing_ReturnsNotInSet()
		{
			var provider = new TestProvider(new FakeCollector(new AddonSet<TestAddon>()));

			var result = provider.Info("unknown-addon", null);

			Assert.Equal(AddonInfoState.NotInSet, result.State);
			Assert.Null(result.Body);
			Assert.Null(result.Diagnostic);
		}

		[Fact]
		public void AppendDiagnostic_WritesCodesMessagesAndExceptions()
		{
			var diagnostic = new AddonDiagnostic
			{
				IsFatal = false,
				Codes = AddonDiagnosticCode.MissingDescription | AddonDiagnosticCode.InvalidIconFormat,
				Messages = ["First message."],
				Exceptions = [new InvalidOperationException("Boom")]
			};
			var builder = new StringBuilder();

			AddonSearchFormatting.AppendDiagnostic(builder, diagnostic);

			var text = builder.ToString();
			Assert.Contains("MissingDescription", text);
			Assert.Contains("InvalidIconFormat", text);
			Assert.Contains("First message.", text);
			Assert.Contains("InvalidOperationException: Boom", text);
		}

		[Fact]
		public void AppendDiagnostic_NullDiagnostic_WritesNothing()
		{
			var builder = new StringBuilder();

			AddonSearchFormatting.AppendDiagnostic(builder, null);

			Assert.Equal(0, builder.Length);
		}
	}
}
