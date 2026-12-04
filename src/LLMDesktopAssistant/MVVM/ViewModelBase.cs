using Avalonia.Threading;
using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.MVVM
{
	/// <summary>
	/// Base class for view models. Implements INotifyPropertyChanged to facilitate data binding.
	/// </summary>
	public class ViewModelBase : NotifyPropertyChanged
	{
		protected static void InvokeUI(Action action, DispatcherPriority? priority = null, CancellationToken cancellationToken = default)
		{
			UIDispatcher.Invoke(action, priority, cancellationToken);
		}

		protected static void PostUI(Action action, DispatcherPriority? priority = null)
		{
			UIDispatcher.Post(action, priority);
		}

		protected static UIDispatcherOperation InvokeUIAsync(Action action, DispatcherPriority? priority = null, CancellationToken cancellationToken = default)
		{
			return UIDispatcher.InvokeAsync(action, priority, cancellationToken);
		}
	}
}
