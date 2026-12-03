using System.Collections.Immutable;
using System.ComponentModel;
using LLMDesktopAssistant.Addons.Management;
using LLMDesktopAssistant.Desktop.Execution;
using LLMDesktopAssistant.Desktop.Scripting.Bash;
using LLMDesktopAssistant.Desktop.Scripting.Batch;
using LLMDesktopAssistant.Desktop.Scripting.PowerShell;
using LLMDesktopAssistant.Desktop.ToolModules.Terminal;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using Microsoft.Extensions.DependencyInjection;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Tools;
using LLMDesktopAssistant.Tools.Execution.Domain;
using LLMDesktopAssistant.Tools.Execution.Executors;
using LLMDesktopAssistant.Tools.Execution.Support;
using LLMDesktopAssistant.Tools.Specifiers;
using LLMDesktopAssistant.Utils;
using Material.Icons;

namespace LLMDesktopAssistant.Desktop.ToolModules
{
	[ToolModule(chatScoped: true)]
	public class ShellExecutionToolModule : TerminalBasedToolModule
	{
		private readonly IWorkingDirectoryAccessService _wdAccess;

		public ShellExecutionToolModule(IWorkingDirectoryAccessService wdAccess,
			IProcessLauncher processLauncher, IAddonManagerInvalidator addonInvalidator)
			: base(processLauncher, addonInvalidator)
		{
			_wdAccess = wdAccess;

			AddTool(new ToolInitializationInfo
			{
				Executor = ExecuteBash,
				StreamingAnalyzer = AnalyzeBash,
				Recomputer = AnalyzeBash,
				SpecifierAnalyzer = AnalyzeBashSpecifier,
				// A shell may touch any file, and what it will do is unknowable: it excludes every other
				// file claim for the duration of the call.
				StaticSyncKeys = [new(ToolSyncKeyKind.AllFiles, string.Empty, ToolSyncAccess.Write)],
				ChatAvailablePredicate = (tool, svc) => GetBashInterpreter(svc).Found,
				Icon = MaterialIconKind.Console,
				Name = "shell-bash",
				Description = "Executes UNIX BASH code from the current working directory, or a *.sh file by path. Examples: `git status`, `./build.sh`",
				NameKey = Locale.GetKey("tool.name.shell-bash"),
				DescriptionKey = Locale.GetKey("tool.description.shell-bash"),
				CategoryKey = Locale.GetKey("tool.category.scripting"),
				DefaultExpectedBehaviour = ToolBehaviour.ExecuteExternalProcess | ToolBehaviour.PossiblyUnexpected | ToolBehaviour.RunTerminal,
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = ExecuteBatch,
				StreamingAnalyzer = AnalyzeBatch,
				Recomputer = AnalyzeBatch,
				SpecifierAnalyzer = AnalyzeBatchSpecifier,
				StaticSyncKeys = [new(ToolSyncKeyKind.AllFiles, string.Empty, ToolSyncAccess.Write)],
				ChatAvailablePredicate = (tool, svc) => GetBatchInterpreter(svc).Found,
				Icon = MaterialIconKind.Console,
				Name = "shell-batch",
				Description = "Executes WINDOWS BATCH code from the current working directory, or a *.bat or *.cmd file by path.",
				NameKey = Locale.GetKey("tool.name.shell-batch"),
				DescriptionKey = Locale.GetKey("tool.description.shell-batch"),
				CategoryKey = Locale.GetKey("tool.category.scripting"),
				DefaultExpectedBehaviour = ToolBehaviour.ExecuteExternalProcess | ToolBehaviour.PossiblyUnexpected | ToolBehaviour.RunTerminal,
			});

			AddTool(new ToolInitializationInfo
			{
				Executor = ExecutePowerShell,
				StreamingAnalyzer = AnalyzePowerShell,
				Recomputer = AnalyzePowerShell,
				SpecifierAnalyzer = AnalyzePowerShellSpecifier,
				StaticSyncKeys = [new(ToolSyncKeyKind.AllFiles, string.Empty, ToolSyncAccess.Write)],
				ChatAvailablePredicate = (tool, svc) => GetPowerShellInterpreter(svc).Found,
				Icon = MaterialIconKind.Powershell,
				Name = "shell-powershell",
				Description = "Executes WINDOWS POWERSHELL code from the current working directory, or a *.ps1 file by path.",
				NameKey = Locale.GetKey("tool.name.shell-powershell"),
				DescriptionKey = Locale.GetKey("tool.description.shell-powershell"),
				CategoryKey = Locale.GetKey("tool.category.scripting"),
				DefaultExpectedBehaviour = ToolBehaviour.ExecuteExternalProcess | ToolBehaviour.PossiblyUnexpected | ToolBehaviour.RunTerminal,
			});
		}

		private static ExecutableResolution GetBashInterpreter(IServiceProvider services)
		{
			var locator = services.GetRequiredService<IBashInterpreterLocator>();
			var configured = services.GetService<IChatSettingsService>()?.Settings.Environment
				.GetEffectiveAdditionalSettings().OfType<BashEnvironmentConfiguration>().FirstOrDefault()?.ExecutablePath;
			return locator.Resolve(configured);
		}

		private static ExecutableResolution GetBatchInterpreter(IServiceProvider services)
		{
			var locator = services.GetRequiredService<IBatchInterpreterLocator>();
			return locator.Resolve();
		}

		private static ExecutableResolution GetPowerShellInterpreter(IServiceProvider services)
		{
			var locator = services.GetRequiredService<IPowerShellInterpreterLocator>();
			var configured = services.GetService<IChatSettingsService>()?.Settings.Environment
				.GetEffectiveAdditionalSettings().OfType<PowerShellEnvironmentConfiguration>().FirstOrDefault()?.ExecutablePath;
			return locator.Resolve(configured);
		}

		private static object? AnalyzeBash(ToolMethodCapability capability, IToolExecutionContext context,
			string? command = null, string? callTitle = null, bool? runTerminal = null)
			=> AnalyzeShell(capability, context, command, callTitle, runTerminal, "bash", ".sh");

		private static object? AnalyzeBatch(ToolMethodCapability capability, IToolExecutionContext context,
			string? command = null, string? callTitle = null, bool? runTerminal = null)
			=> AnalyzeShell(capability, context, command, callTitle, runTerminal, "batch", ".bat", ".cmd");

		private static object? AnalyzePowerShell(ToolMethodCapability capability, IToolExecutionContext context,
			string? command = null, string? callTitle = null, bool? runTerminal = null)
			=> AnalyzeShell(capability, context, command, callTitle, runTerminal, "powershell", ".ps1");

		private static object? AnalyzeShell(ToolMethodCapability capability, IToolExecutionContext context,
			string? command, string? callTitle, bool? runTerminal, string language, params string[] extensions)
		{
			var streaming = capability == ToolMethodCapability.Streaming;

			var truncated = ScriptPreview.Update(context, command,
				ScriptPreview.LanguageFor(command, language, extensions),
				ScriptPreview.PromptFor(command, extensions),
				streaming);

			context.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, command, streaming));

			if (streaming)
				return truncated ? StreamingToolAnalysisResult.Stop : StreamingToolAnalysisResult.Continue;

			context.Call.ExpectedBehaviour = context.DeclaredBehaviour
				.Without(ToolBehaviour.RunTerminal)
				.With(runTerminal is true ? ToolBehaviour.RunTerminal : ToolBehaviour.None);

			return null;
		}

		private Task<ToolExecutionResult> ExecuteBash(
			IToolExecutionContext context,
			[Description(ToolArgumentDescriptions.CallTitle)] string callTitle,
			[Description("The bash code to run, or a path to a *.sh file.")]
			[MainArgument] string command,
			[Description("Whether to run the output in an embedded terminal emulator. Use `true` for long-running scripts.")] bool runTerminal,
			[Description("Whether to wait for the script to finish before returning. Use false for fire-and-forget scripts.")] bool wait = true,
			CancellationToken cancellationToken = default)
		{
			context.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, command, streaming: false));

			var interpreter = GetBashInterpreter(context.Services);
			if (!interpreter.Found)
			{
				context.Call.SetResult(interpreter.Problem ?? "No bash interpreter was found on this machine.");
				return Task.FromResult(ToolExecutionResult.Failed);
			}

			var workDir = _wdAccess.GetWorkingDirectory();
			var isPath = ScriptPreview.IsPath(command, ".sh");
			var fullPath = isPath ? _wdAccess.AccessPath(command, DirectoryAccessMode.Execute) : null;

			return Run(new TerminalToolRunParameters
			{
				Wait = wait,
				ProcessParameters = new ProcessLaunchParameters
				{
					ProcessName = "Bash",
					RunInTerminal = runTerminal,
					FileName = interpreter.Path!,
					Arguments = isPath ? ImmutableList.Create(fullPath!) : ImmutableList.Create("-c", command),
					WorkingDirectory = workDir
				}
			}, context, cancellationToken);
		}

		private Task<ToolExecutionResult> ExecuteBatch(
			IToolExecutionContext context,
			[Description(ToolArgumentDescriptions.CallTitle)] string callTitle,
			[Description("The batch code to run, or a path to a *.bat or *.cmd file.")]
			[MainArgument] string command,
			[Description("Whether to run the output in an embedded terminal emulator. Use `true` for long-running scripts.")] bool runTerminal,
			[Description("Whether to wait for the script to finish before returning. Use false for fire-and-forget scripts.")] bool wait = true,
			CancellationToken cancellationToken = default)
		{
			context.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, command, streaming: false));

			var interpreter = GetBatchInterpreter(context.Services);
			if (!interpreter.Found)
			{
				context.Call.SetResult(interpreter.Problem ?? "No command processor was found on this machine.");
				return Task.FromResult(ToolExecutionResult.Failed);
			}

			var workDir = _wdAccess.GetWorkingDirectory();
			var isPath = ScriptPreview.IsPath(command, ".bat", ".cmd");
			var fullPath = isPath ? _wdAccess.AccessPath(command, DirectoryAccessMode.Execute) : null;
			var target = isPath ? fullPath! : command;

			return Run(new TerminalToolRunParameters
			{
				Wait = wait,
				ProcessParameters = new ProcessLaunchParameters
				{
					ProcessName = "Batch",
					RunInTerminal = runTerminal,
					FileName = interpreter.Path!,
					Arguments = ImmutableList.Create("/c", $"\"{target}\""),
					VerbatimArguments = true,
					WorkingDirectory = workDir
				}
			}, context, cancellationToken);
		}

		private Task<ToolExecutionResult> ExecutePowerShell(
			IToolExecutionContext context,
			[Description(ToolArgumentDescriptions.CallTitle)] string callTitle,
			[Description("The powershell code to run, or a path to a *.ps1 file.")]
			[MainArgument] string command,
			[Description("Whether to run the output in an embedded terminal emulator. Use `true` for long-running scripts.")] bool runTerminal,
			[Description("Whether to wait for the script to finish before returning. Use false for fire-and-forget scripts.")] bool wait = true,
			CancellationToken cancellationToken = default)
		{
			context.Call.SetStatusTitle(ScriptToolStatus.Compose(callTitle, command, streaming: false));

			var interpreter = GetPowerShellInterpreter(context.Services);
			if (!interpreter.Found)
			{
				context.Call.SetResult(interpreter.Problem ?? "No PowerShell interpreter was found on this machine.");
				return Task.FromResult(ToolExecutionResult.Failed);
			}

			var workDir = _wdAccess.GetWorkingDirectory();
			var isPath = ScriptPreview.IsPath(command, ".ps1");
			var fullPath = isPath ? _wdAccess.AccessPath(command, DirectoryAccessMode.Execute) : null;

			return Run(new TerminalToolRunParameters
			{
				Wait = wait,
				ProcessParameters = new ProcessLaunchParameters
				{
					ProcessName = "PowerShell",
					RunInTerminal = runTerminal,
					FileName = interpreter.Path!,
					Arguments = isPath ? ImmutableList.Create("-File", fullPath!) : ImmutableList.Create("-Command", command),
					WorkingDirectory = workDir
				}
			}, context, cancellationToken);
		}

		private SpecifierMatchResult AnalyzeBashSpecifier(
			Specifier specifier,
			string command,
			bool? runTerminal = null,
			bool? wait = null)
		{
			return SpecifierMatcher.Match(specifier,
				ShellTargets(ShellCommandSplitter.Split(command), runTerminal is true, wait is not false));
		}

		private SpecifierMatchResult AnalyzeBatchSpecifier(
			Specifier specifier,
			string command,
			bool? runTerminal = null,
			bool? wait = null)
		{
			return SpecifierMatcher.Match(specifier, ShellTargets(
				ShellCommandSplitter.Split(command, singleAmpersandIsSeparator: true), runTerminal is true, wait is not false));
		}

		private SpecifierMatchResult AnalyzePowerShellSpecifier(
			Specifier specifier,
			string command,
			bool? runTerminal = null,
			bool? wait = null)
		{
			return SpecifierMatcher.Match(specifier,
				ShellTargets(ShellCommandSplitter.Split(command), runTerminal is true, wait is not false));
		}

		/// <summary>
		/// Builds the targets of a shell call: the split commands as the main argument - an unnamed literal
		/// covers them - and the flags as named ones.
		/// </summary>
		private static IEnumerable<SpecifierTarget> ShellTargets(IEnumerable<string> parts,
			bool runTerminal, bool wait)
		{
			foreach (var part in parts)
				yield return SpecifierTarget.Text(part);

			yield return SpecifierTarget.Parameter("runTerminal", runTerminal ? "true" : "false");
			yield return SpecifierTarget.Parameter("wait", wait ? "true" : "false");
		}
	}
}
