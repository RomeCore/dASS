using System.Collections.Specialized;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.MVVM.Additional.Tool;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.MVVM.Messages
{
	/// <summary>
	/// Routes the tool call's additional data into its three surfaces: the header strip, the collapsible body
	/// and the message-part chips.
	/// </summary>
	/// <remarks>
	/// Each surface owns its own live filter over the call's collection, the same way the chat's surfaces do;
	/// the collection itself stays indifferent to which surfaces exist.
	/// </remarks>
	public class ToolCallAdditionalDataViewModel : ViewModelBase
	{
		/// <summary>
		/// The message-part chips, rendered under the behaviour chips and never removable here.
		/// </summary>
		public AdditionalMessagePartsViewModel Parts { get; }

		/// <summary>
		/// The header-strip payloads, in collection order.
		/// </summary>
		public FilteredObservableCollection<AdditionalChatData> Header { get; }

		/// <summary>
		/// Everything the card body shows: neither header envelopes nor parts.
		/// </summary>
		public FilteredObservableCollection<AdditionalChatData> Body { get; }

		/// <summary>
		/// Whether the header strip has anything to show.
		/// </summary>
		public bool HasHeader => Header.Count > 0;

		/// <summary>
		/// Whether the body has anything to show; the collapse control exists only then.
		/// </summary>
		public bool HasBody => Body.Count > 0;

		/// <summary>
		/// Sets the alignment of the part chips.
		/// </summary>
		public MessageAlignment Alignment
		{
			set => Parts.Alignment = value;
		}

		/// <summary>
		/// Initializes the router over the call's collection.
		/// </summary>
		/// <param name="source">The tool call's additional data.</param>
		public ToolCallAdditionalDataViewModel(AdditionalChatDataCollection source)
		{
			Parts = new AdditionalMessagePartsViewModel(source);
			Header = new FilteredObservableCollection<AdditionalChatData>(source,
				item => item is AdditionalChatDataToolHeaderItem);
			Body = new FilteredObservableCollection<AdditionalChatData>(source,
				item => item is not AdditionalChatDataToolHeaderItem and not AdditionalMessagePart);

			Header.CollectionChanged += OnHeaderChanged;
			Body.CollectionChanged += OnBodyChanged;
		}

		private void OnHeaderChanged(object? sender, NotifyCollectionChangedEventArgs e)
			=> RaisePropertyChanged(nameof(HasHeader));

		private void OnBodyChanged(object? sender, NotifyCollectionChangedEventArgs e)
			=> RaisePropertyChanged(nameof(HasBody));

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
				return;

			Header.CollectionChanged -= OnHeaderChanged;
			Body.CollectionChanged -= OnBodyChanged;
			Header.Dispose();
			Body.Dispose();
			Parts.Dispose();
		}
	}
}
