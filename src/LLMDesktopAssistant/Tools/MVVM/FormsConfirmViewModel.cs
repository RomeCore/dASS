using CommunityToolkit.Mvvm.Input;
using LiteDB;
using LLMDesktopAssistant.LLM.MVVM.Additional;

namespace LLMDesktopAssistant.Tools.MVVM;

[ViewModelFor(typeof(FormsConfirmView))]
public class FormsConfirmViewModel : AdditionalChatData
{
	private readonly TaskCompletionSource<bool> _tcs = new();

	[BsonIgnore]
	public Task<bool> Result => _tcs.Task;

	private string _title = string.Empty;
	public string Title
	{
		get => _title;
		set => SetProperty(ref _title, value);
	}

	private string _description = string.Empty;
	public string Description
	{
		get => _description;
		set => SetProperty(ref _description, value);
	}

	private string _confirmText = "OK";
	public string ConfirmText
	{
		get => _confirmText;
		set => SetProperty(ref _confirmText, value);
	}

	private string _cancelText = "Cancel";
	public string CancelText
	{
		get => _cancelText;
		set => SetProperty(ref _cancelText, value);
	}

	private bool _isDanger;
	public bool IsDanger
	{
		get => _isDanger;
		set => SetProperty(ref _isDanger, value);
	}

	private bool _isResultSet;
	public bool IsResultSet
	{
		get => _isResultSet;
		private set => SetProperty(ref _isResultSet, value);
	}

	/// <summary>
	/// Locks the form after it was restored from the database: the tool that awaited the answer is gone.
	/// </summary>
	public override void Seal() => IsResultSet = true;

	private bool _isConfirmed;
	public bool IsConfirmed
	{
		get => _isConfirmed;
		private set => SetProperty(ref _isConfirmed, value);
	}

	[BsonIgnore]
	public IRelayCommand ConfirmCommand { get; }

	[BsonIgnore]
	public IRelayCommand CancelCommand { get; }

	public void Confirm()
	{
		if (IsResultSet) return;
		IsResultSet = true;
		IsConfirmed = true;
		_tcs.TrySetResult(true);
	}

	public void Cancel()
	{
		if (IsResultSet) return;
		IsResultSet = true;
		IsConfirmed = false;
		_tcs.TrySetResult(false);
	}

	public FormsConfirmViewModel()
	{
		ConfirmCommand = new RelayCommand(Confirm, () => !IsResultSet);
		CancelCommand = new RelayCommand(Cancel, () => !IsResultSet);
	}
}
