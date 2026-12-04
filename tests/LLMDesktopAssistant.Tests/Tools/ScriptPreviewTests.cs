using LLMDesktopAssistant.LLM.MVVM.Additional.Script;
using LLMDesktopAssistant.Tools.Execution.Support;

namespace LLMDesktopAssistant.Tests.Tools
{
	public class ScriptPreviewTests
	{
		[Fact]
		public void IsPath_RecognizesSingleTokenWithExtension()
		{
			Assert.True(ScriptPreview.IsPath("./build.sh", ".sh"));
			Assert.True(ScriptPreview.IsPath("C:\\x\\build.PS1", ".ps1"));
			Assert.True(ScriptPreview.IsPath("script.alua", ".lua", ".alua"));
			Assert.False(ScriptPreview.IsPath("cat script.sh", ".sh"));
			Assert.False(ScriptPreview.IsPath("\"my script.sh\"", ".sh"));
			Assert.False(ScriptPreview.IsPath(null, ".sh"));
		}

		[Fact]
		public void PromptFor_OnlySingleLineScript()
		{
			Assert.Equal("$ ", ScriptPreview.PromptFor("git status", ".sh"));
			Assert.Null(ScriptPreview.PromptFor("echo a\necho b", ".sh"));
			Assert.Null(ScriptPreview.PromptFor("./build.sh", ".sh"));
			Assert.Null(ScriptPreview.PromptFor("  ", ".sh"));
		}

		[Fact]
		public void Apply_TruncatesByLines()
		{
			var part = new ScriptPreviewAdditionalData();
			part.Apply(string.Join('\n', Enumerable.Range(1, 25)), "bash", "$ ", streaming: false);

			Assert.Equal(ScriptPreviewAdditionalData.MaxLines, part.Code!.Split('\n').Length);
			Assert.Equal(5, part.HiddenLines);
			Assert.True(part.IsTruncated);
			Assert.NotNull(part.FooterText);
			Assert.Equal("$ ", part.Prompt);
		}

		[Fact]
		public void Apply_TruncatesByChars()
		{
			var part = new ScriptPreviewAdditionalData();
			part.Apply(new string('x', ScriptPreviewAdditionalData.MaxChars + 100), "bash", null, streaming: false);

			Assert.Equal(ScriptPreviewAdditionalData.MaxChars, part.Code!.Length);
			Assert.Equal(0, part.HiddenLines);
			Assert.True(part.IsTruncated);
		}

		[Fact]
		public void Apply_StreamingDoesNotClaimHiddenLines()
		{
			var part = new ScriptPreviewAdditionalData();
			part.Apply(string.Join('\n', Enumerable.Range(1, 25)), "bash", null, streaming: true);

			Assert.True(part.IsTruncated);
			Assert.Equal(0, part.HiddenLines);
		}

		[Fact]
		public void CountLines_IgnoresTrailingBreak()
		{
			Assert.Equal(2, ScriptToolStatus.CountLines("a\nb\n"));
			Assert.Equal(0, ScriptToolStatus.CountLines(" "));
		}
	}
}
