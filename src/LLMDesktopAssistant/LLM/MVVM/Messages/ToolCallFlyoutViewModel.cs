using System.ComponentModel;
using Avalonia.Input.Platform;
using CommunityToolkit.Mvvm.Input;
using LLMDesktopAssistant.Controls.Markdown.Selection;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// The view model backing the tool call flyout (arguments, result and copy commands).
	/// Created lazily by <see cref="ToolCallViewModel.Flyout"/>.
	/// </summary>
	[ViewModelFor(typeof(ToolCallFlyoutView))]
	public class ToolCallFlyoutViewModel : ViewModelBase
	{
		private readonly ToolCall _toolCall;

		public ToolCallViewModel Parent { get; }
		public LocaleKeyBase ToolTitle { get; }
		public string ToolName { get; }
		public string ToolCallId { get; }

		private string _arguments = string.Empty;
		public string Arguments
		{
			get => _arguments;
			set => SetProperty(ref _arguments, value);
		}

		/// <summary>
		/// Gets the result of the call, or <see langword="null"/>.
		/// </summary>
		public string? Result => _toolCall.ResultContent;

		/// <summary>
		/// Gets whether the result is markdown.
		/// </summary>
		public bool UseMarkdown => _toolCall.UseMarkdown;

		/// <summary>
		/// Gets the card's copy command: the flyout and the card menu copy the same thing.
		/// </summary>
		public ICommand CopyArgumentsCommand => Parent.CopyArgumentsCommand;

		/// <summary>
		/// Gets the card's copy command: the flyout and the card menu copy the same thing.
		/// </summary>
		public ICommand CopyResultCommand => Parent.CopyResultCommand;

		public ToolCallFlyoutViewModel(ToolCallViewModel parent)
		{
			Parent = parent;
			_toolCall = parent.ToolCall;
			ToolTitle = parent.ToolTitle;
			ToolName = parent.ToolName;
			ToolCallId = parent.ToolCallId;

			Arguments = FormatArguments(_toolCall.Arguments);

			_toolCall.PropertyChanged += OnToolCallPropertyChanged;
		}

		void OnToolCallPropertyChanged(object? s, PropertyChangedEventArgs e)
		{
			InvokeUI(() =>
			{
				// Formatting parses the arguments, so it runs only when they changed; the other two are plain
				// projections and follow every change of the call.
				if (e.PropertyName is nameof(ToolCall.Arguments))
					Arguments = FormatArguments(_toolCall.Arguments);

				RaisePropertyChanged(nameof(Arguments));
				RaisePropertyChanged(nameof(Result));
				RaisePropertyChanged(nameof(UseMarkdown));
			});
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (disposing)
			{
				_toolCall.PropertyChanged -= OnToolCallPropertyChanged;
			}
		}

		private static string FormatArguments(string raw)
		{
			try
			{
				return ToolCallArgumentFormatter.FormatToMarkdown(TolerantJsonParser.Parse(raw));
			}
			catch
			{
				return "```json\n" + raw + "\n```";
			}
		}
	}
}
