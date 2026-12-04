using System.Text.Json.Nodes;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Tests.Tools;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Implementations.Filesystem;

namespace LLMDesktopAssistant.Tests.ToolModules;

/// <summary>
/// Tests for the <see cref="FilesystemGrepToolModule"/> class. The path argument names a directory
/// or one file, so the cases here cover the three shapes a caller writes: one file, a directory with
/// an include glob, and a name that does not exist. The rest pin the output format and the filters,
/// because those are what a model reads.
/// </summary>
public class FilesystemGrepToolModuleTests
{
	private sealed class TempDirFileAccess(string root) : IWorkingDirectoryAccessService
	{
		public string CheckedAccessPath(string path, DirectoryAccessMode mode, out bool isAccessed)
		{
			isAccessed = true;
			return Path.Combine(root, path);
		}

		public string GetWorkingDirectory() => root;
	}

	private sealed class TempDir : IDisposable
	{
		public string Root { get; } = Path.Combine(Path.GetTempPath(), "fs-grep-tests-" + Guid.NewGuid().ToString("N"));

		public TempDir() => Directory.CreateDirectory(Root);

		public string Write(string relativePath, string content)
		{
			var fullPath = Path.Combine(Root, relativePath);
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
			File.WriteAllText(fullPath, content);
			return fullPath;
		}

		public void WriteBytes(string relativePath, byte[] content)
		{
			var fullPath = Path.Combine(Root, relativePath);
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
			File.WriteAllBytes(fullPath, content);
		}

		public void Dispose()
		{
			try
			{
				Directory.Delete(Root, true);
			}
			catch
			{
				// Best effort cleanup
			}
		}
	}

	private static ToolInfo GetGrepTool(string root)
	{
		var module = new FilesystemGrepToolModule(new TempDirFileAccess(root));
		return module.GetTools().Single(tool => tool.Name == "fs-grep");
	}

	private static Task<LLMDesktopAssistant.LLM.Domain.ToolCall> ExecuteAsync(ToolInfo tool, JsonObject args) =>
		ToolTestContext.ExecuteAsync(tool, args);

	private static Task<LLMDesktopAssistant.LLM.Domain.ToolCall> ExecuteAsync(ToolInfo tool, string path,
		string pattern, params (string Name, JsonNode Value)[] extra)
	{
		var args = new JsonObject
		{
			["path"] = path,
			["pattern"] = pattern
		};

		foreach (var (name, value) in extra)
			args[name] = value;

		return ExecuteAsync(tool, args);
	}

	[Fact]
	public async Task FileInASubdirectory_IsSearched()
	{
		using var temp = new TempDir();
		temp.Write("src/a.cs", "public class A { }");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "src/a.cs", "class");

		Assert.Contains("public class A", result.ResultContent);
	}

	[Fact]
	public async Task Directory_IsSearchedRecursivelyWithTheDefaultInclude()
	{
		using var temp = new TempDir();
		temp.Write("src/a.cs", "public class A { }");
		temp.Write("src/deep/b.cs", "public class B { }");
		temp.Write("docs/readme.md", "public class Docs { }");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "src", "class");

		Assert.Contains("public class A", result.ResultContent);
		Assert.Contains("public class B", result.ResultContent);
		Assert.DoesNotContain("public class Docs", result.ResultContent);
	}

	[Fact]
	public async Task IncludeWithoutRecursion_StaysInOneDirectory()
	{
		using var temp = new TempDir();
		temp.Write("src/a.cs", "public class A { }");
		temp.Write("src/deep/b.cs", "public class B { }");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "src", "class", ("include", "*.cs"));

		Assert.Contains("class A", result.ResultContent);
		Assert.DoesNotContain("class B", result.ResultContent);
	}

	[Fact]
	public async Task BareFileName_IsSearched()
	{
		using var temp = new TempDir();
		temp.Write("root.txt", "needle");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "root.txt", "needle");

		Assert.Contains("needle", result.ResultContent);
	}

	[Fact]
	public async Task MissingPath_IsReportedAsNotFound()
	{
		using var temp = new TempDir();

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "nope/a.cs", "class");

		Assert.Contains("Path not found", result.ResultContent);
	}

	[Fact]
	public async Task MatchAndContextLines_UseTheColonAndDashSeparators()
	{
		using var temp = new TempDir();
		temp.Write("a.txt", "one\ntwo target\nthree");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "a.txt", "target",
			("beforeContext", 1), ("afterContext", 1));

		Assert.Contains("1- one", result.ResultContent);
		Assert.Contains("2: two target", result.ResultContent);
		Assert.Contains("3- three", result.ResultContent);
	}

	[Fact]
	public async Task Files_AreSeparatedByABlankLine()
	{
		using var temp = new TempDir();
		temp.Write("a.txt", "needle");
		temp.Write("b.txt", "needle");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), ".", "needle");

		Assert.Contains($"{Environment.NewLine}{Environment.NewLine}--- ", result.ResultContent);
	}

	[Fact]
	public async Task BinaryFile_IsSkippedAndReported()
	{
		using var temp = new TempDir();
		temp.Write("text.txt", "needle");
		temp.WriteBytes("blob.bin", [0x6e, 0x65, 0x00, 0x65, 0x64, 0x6c, 0x65]);

		var result = await ExecuteAsync(GetGrepTool(temp.Root), ".", "needle");

		Assert.Contains("needle", result.ResultContent);
		Assert.Contains("1 binary", result.ResultContent);
	}

	[Fact]
	public async Task FixedStrings_TreatsThePatternAsLiteral()
	{
		using var temp = new TempDir();
		temp.Write("a.txt", "axb");
		temp.Write("b.txt", "a.b");

		var regex = await ExecuteAsync(GetGrepTool(temp.Root), ".", "a.b");
		var literal = await ExecuteAsync(GetGrepTool(temp.Root), ".", "a.b", ("fixedStrings", true));

		Assert.Contains("axb", regex.ResultContent);
		Assert.Contains("a.b", literal.ResultContent);
		Assert.DoesNotContain("axb", literal.ResultContent);
	}

	[Fact]
	public async Task Exclude_DropsTheFilesItMatches()
	{
		using var temp = new TempDir();
		temp.Write("src/a.cs", "needle");
		temp.Write("src/b.md", "needle");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "src", "needle",
			("exclude", new JsonArray("**/*.md")));

		Assert.Contains("a.cs", result.ResultContent);
		Assert.DoesNotContain("b.md", result.ResultContent);
	}

	[Fact]
	public async Task ZeroLimits_MeanUnlimited()
	{
		using var temp = new TempDir();

		for (var i = 0; i < 80; i++)
			temp.Write($"src/file{i}.txt", "needle");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "src", "needle",
			("limitFiles", 0), ("limitLinesPerFile", 0));

		Assert.Equal(80, result.StructuredResult!["files"]!.AsArray().Count);
		Assert.DoesNotContain("(results truncated", result.ResultContent);
	}

	[Fact]
	public async Task OnlyMatching_ReturnsTheMatchedText()
	{
		using var temp = new TempDir();
		temp.Write("a.txt", "before needle after");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "a.txt", "needle",
			("onlyMatching", true));

		Assert.Contains("1: needle", result.ResultContent);
		Assert.DoesNotContain("before needle after", result.ResultContent);
	}

	[Fact]
	public async Task StructuredResult_CarriesTheSameMatches()
	{
		using var temp = new TempDir();
		temp.Write("a.txt", "needle");

		var result = await ExecuteAsync(GetGrepTool(temp.Root), "a.txt", "needle");

		var files = result.StructuredResult!["files"]!.AsArray();
		Assert.Single(files);
		Assert.Equal(1, files[0]!["matches"]!.GetValue<int>());
		Assert.Equal("needle", files[0]!["lines"]![0]!["text"]!.GetValue<string>());
	}
}
