using System.ComponentModel;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.Services;
using Material.Icons;

namespace LLMDesktopAssistant.LLM.MVVM;

[ViewModelFor(typeof(ChatStatusView))]
public class ChatStatusViewModel : ViewModelBase
{
	private readonly IChatStatusService _statusService;

	/// <summary>
	/// Whether the status is currently visible.
	/// </summary>
	public bool IsActive => _statusService.Text != null;

	/// <summary>
	/// The icon to display based on the current chat status.
	/// </summary>
	public VisualIconKind IconKind => _statusService.Icon;

	/// <summary>
	/// The current status text directly from the chat status service.
	/// </summary>
	public string? StatusText => _statusService.Text;

	public ChatStatusViewModel(Chat chat)
	{
		_statusService = chat.Services.GetRequiredService<IChatStatusService>();
		_statusService.PropertyChanged += OnStatusServicePropertyChanged;
	}

	private void OnStatusServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(IChatStatusService.Text) or nameof(IChatStatusService.Icon))
		{
			InvokeUI(() =>
			{
				RaisePropertyChanged(nameof(IsActive));
				RaisePropertyChanged(nameof(IconKind));
				RaisePropertyChanged(nameof(StatusText));
			});
		}
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
			_statusService.PropertyChanged -= OnStatusServicePropertyChanged;
	}
}
