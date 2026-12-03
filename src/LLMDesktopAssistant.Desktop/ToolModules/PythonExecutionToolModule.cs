using System.ComponentModel;
using System.IO;
using LLMDesktopAssistant.Addons.Management;
using LLMDesktopAssistant.Desktop.Execution;
using LLMDesktopAssistant.Desktop.Scripting.Python;
using LLMDesktopAssistant.Desktop.ToolModules.Terminal;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Executors;
using LLMDesktopAssistant.Tools.Execution.Support;
using Material.Icons;

namespace LLMDesktopAssistant.Desktop.ToolModules
{
	/// <summary>
	/// Terminal-based Python execution tool module.
	/// </summary>
	[ToolModule]
	public class PythonExecutionToolModule : TerminalBasedToolModule
	{
		private static readonly string[] _windowsShellExtensions = [".bat", ".cmd"];
		private static readonly string[] _unixShellExtensions = [".sh"];

		private readonly IChatSettingsService _chatSettings;
		private readonly IWorkingDirectoryAccessService _fileAccess;
		private readonly PythonHelperService _pythonHelperService;

		public PythonExecutionToolModule(IChatSettingsService chatSettings, IWorkingDirectoryAccessService fileAccess,
			PythonHelperService pythonHelperService, IProcessLauncher processLauncher, IAddonManagerInvalidator addonInvalidator)
			: base(processLauncher, addonInvalidator)
		{
			_chatSettings = chatSettings;
			_fileAccess = fileAccess;
			_pythonHelperService = pythonHelperService;

			AddTool(new ToolInitializationInfo
			{
				Executor = Execute,
				StreamingAnalyzer = AnalyzePython,
				Recomputer = AnalyzePython,
				// Reports whatever the script does: a Python run is a process launch, so it excludes every file claim.
				StaticSyncKeys = [new(ToolSyncKeyKind.AllFiles, string.Empty, ToolSyncAccess.Write)],
				Icon = MaterialIconKind.LanguagePython,
				Name = "execute-python",
				Description = "Executes Python in isolated virtual environment (global variables are not accessible between scripts) from the working directory. It returns STDOUT of the executed code (e.g., print('Hello World!') should return 'Hello World!'). Displays live output in a terminal.",
				NameKey = Locale.GetKey("tool.name.execute-python"),
				DescriptionKey = Locale.GetKey("tool.description.execute-python"),
				CategoryKey = Locale.GetConstKey("Python"),
				DefaultExpectedBehaviour = ToolBehaviour.ExecuteExternalProcess | ToolBehaviour.PossiblyUnexpected | ToolBehaviour.RunTerminal
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = ExecuteVenvShell,
				StreamingAnalyzer = AnalyzeVenvShell,
				Recomputer = AnalyzeVenvShell,
				StaticSyncKeys = [new(ToolSyncKeyKind.AllFiles, string.Empty, ToolSyncAccess.Write)],
				Icon = MaterialIconKind.LanguagePython,
				Name = "execute-python_venv_shell",
				Description = "Executes shell code in a Python's virtual environment from the working directory, or a script file by path. Useful for installing packages via 'pip'. Displays live output in a terminal.",
				NameKey = Locale.GetKey("tool.name.execute-python_venv_shell"),
				DescriptionKey = Locale.GetKey("tool.description.execute-python_venv_shell"),
				CategoryKey = Locale.GetConstKey("Python"),
				DefaultExpectedBehaviour = ToolBehaviour.ExecuteExternalProcess | ToolBehaviour.PossiblyUnexpected | ToolBehaviour.RunTerminal
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = GetInstalledPackagesList,
				Name = "python-get_installed_packages_list",
				Description = "Returns the list of installed packages in the current Python's virtual environment.",
				NameKey = Locale.GetKey("tool.name.python-get_installed_packages_list"),
				DescriptionKey = Locale.GetKey("tool.description.python-get_installed_packages_list"),
				CategoryKey = Locale.GetConstKey("Python"),
				DefaultExpectedBehaviour = ToolBehaviour.ExecuteExternalProcess
			});
		}

		private static bool IsPythonPath(string? python)
			=> !string.IsNullOrEmpty(python)
				&& !python.Contains('\n') && !python.Contains('\r')
				&& python.EndsWith(".py", StringComparison.OrdinalIgnoreCase);

		private static string[] ShellExtensions()
			=> OperatingSystem.IsWindows() ? _windowsShellExtensions : _unixShellExtensions;

		private static object? AnalyzePython(ToolMethodCapability capability, IToolExecutionContext ctx,
			string? python = null, string? callTitle = null, bool? runTerminal = null)
		{
			var streaming = capability == ToolMethodCapability.Streaming;
			var isPath = IsPythonPath(python);

			var truncated = ScriptPreview.Update(ctx, python,
				isPath ? null : "python", null, streaming);

			ctx.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, python, streaming));

			if (streaming)
				return truncated ? StreamingToolAnalysisResult.Stop : StreamingToolAnalysisResult.Continue;

			ctx.Call.ExpectedBehaviour = ctx.DeclaredBehaviour
				.Without(ToolBehaviour.RunTerminal)
				.With(runTerminal is true ? ToolBehaviour.RunTerminal : ToolBehaviour.None);

			return null;
		}

		private static object? AnalyzeVenvShell(ToolMethodCapability capability, IToolExecutionContext ctx,
			string? shell = null, string? callTitle = null, bool? runTerminal = null)
		{
			var streaming = capability == ToolMethodCapability.Streaming;
			var extensions = ShellExtensions();
			var language = OperatingSystem.IsWindows() ? "batch" : "bash";

			var truncated = ScriptPreview.Update(ctx, shell,
				ScriptPreview.LanguageFor(shell, language, extensions),
				ScriptPreview.PromptFor(shell, extensions),
				streaming);

			ctx.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, shell, streaming));

			if (streaming)
				return truncated ? StreamingToolAnalysisResult.Stop : StreamingToolAnalysisResult.Continue;

			ctx.Call.ExpectedBehaviour = ctx.DeclaredBehaviour
				.Without(ToolBehaviour.RunTerminal)
				.With(runTerminal is true ? ToolBehaviour.RunTerminal : ToolBehaviour.None);

			return null;
		}

		/// <summary>
		/// Executes a Python script in the terminal with live output.
		/// </summary>
		public async Task<ToolExecutionResult> Execute(
			[Description(ToolArgumentDescriptions.CallTitle)] string callTitle,
			[Description("The Python code to execute or the path to *.py file.")] string python,
			[Description("Whether to run the output in an embedded terminal emulator. Use `true` for long-running scripts.")] bool runTerminal,
			IToolExecutionContext context,
			CancellationToken cancellationToken = default)
		{
			context.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, python, streaming: false));

			var workDir = _chatSettings.Settings.Environment.GetEffectiveWorkingDirectories().GetWorkingDirectory();

			string pyFile;
			bool isTemporaryFile;
			if (IsPythonPath(python))
			{
				// Treat as a file path
				pyFile = _fileAccess.AccessPath(python, DirectoryAccessMode.Execute);
				python = File.ReadAllText(pyFile);

				// Ensure the script is UTF-8 encoded
				python = $"""
				import sys
				sys.stdout.reconfigure(encoding="utf-8")
				sys.stderr.reconfigure(encoding="utf-8")
				{python}
				""";

				// Write to a temporary file
				pyFile = Path.GetFullPath(Path.Combine(workDir, $"_dass_temp_{Guid.NewGuid()}.py"));
				File.WriteAllText(pyFile, python);
				isTemporaryFile = true;
			}
			else
			{
				// Ensure the script is UTF-8 encoded
				python = $"""
				import sys
				sys.stdout.reconfigure(encoding="utf-8")
				sys.stderr.reconfigure(encoding="utf-8")
				{python}
				""";

				// Write to a temporary file
				pyFile = Path.GetFullPath(Path.Combine(workDir, $"_dass_temp_{Guid.NewGuid()}.py"));
				File.WriteAllText(pyFile, python);
				isTemporaryFile = true;
			}

			try
			{
				// Run in terminal
				var result = Run(new TerminalToolRunParameters
				{
					ProcessParameters = _pythonHelperService.CreateLaunchParameters(_chatSettings.Settings.Environment,
						$"python \"{pyFile}\"", "Python", runTerminal, false)
				}, context, cancellationToken);

				_ = result.ContinueWith(t =>
				{
					try
					{
						if (isTemporaryFile && File.Exists(pyFile))
							File.Delete(pyFile);
					}
					catch { }
				}, CancellationToken.None);

				return await result;
			}
			catch (Exception ex)
			{
				try
				{
					if (isTemporaryFile && File.Exists(pyFile))
						File.Delete(pyFile);
				}
				catch { }

				context.Call.SetResult("Error running Python script: " + ex.Message);
				return ToolExecutionResult.Failed;
			}
		}

		/// <summary>
		/// Executes a shell command in the Python virtual environment via terminal.
		/// </summary>
		public Task<ToolExecutionResult> ExecuteVenvShell(
			[Description(ToolArgumentDescriptions.CallTitle)] string callTitle,
			[Description("The shell command to run in the Python's virtual environment, or a path to a script file.")] string shell,
			[Description("Whether to run the output in an embedded terminal emulator. Use `true` for long-running scripts.")] bool runTerminal,
			IToolExecutionContext context,
			CancellationToken cancellationToken = default)
		{
			context.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, shell, streaming: false));

			var command = shell;
			if (ScriptPreview.IsPath(shell, ShellExtensions()))
				command = _fileAccess.AccessPath(shell, DirectoryAccessMode.Execute);

			return Run(new TerminalToolRunParameters
			{
				ProcessParameters = _pythonHelperService.CreateLaunchParameters(_chatSettings.Settings.Environment,
					command, "Python Shell", runTerminal, false)
			}, context, cancellationToken);
		}

		/// <summary>
		/// Gets the list of installed packages in the current Python virtual environment.
		/// </summary>
		public Task<ToolExecutionResult> GetInstalledPackagesList(
			IToolExecutionContext context, CancellationToken cancellationToken = default)
		{
			return Run(new TerminalToolRunParameters
			{
				ProcessParameters = _pythonHelperService.CreateLaunchParameters(_chatSettings.Settings.Environment,
					"pip list", "Python Shell", false, false)
			}, context, cancellationToken);
		}
	}
}
