using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace LLMDesktopAssistant.Utils
{
	/// <summary>
	/// Tracks changes to an object and its nested properties/collections by subscribing to
	/// <see cref="INotifyPropertyChanged"/> and <see cref="INotifyCollectionChanged"/> events.
	/// </summary>
	/// <remarks>
	/// Automatically tracks:
	/// - Property changes through INotifyPropertyChanged <br/>
	/// - Collection changes through INotifyCollectionChanged <br/>
	/// - Nested objects and collections <para/>
	/// 
	/// The tracker maintains a deep graph of tracked objects and cleans up event handlers
	/// when disposed.
	/// </remarks>
	public class ChangeTracker : IDisposable
	{
		public class UntrackedAttribute : Attribute { } // Custom attribute to mark properties that should not be tracked

		public class PropertyPathStack : IEnumerable<string>
		{
			public required string Part { get; init; }

			public required PropertyPathStack? Parent { get; init; }

			public string First => Parent?.First ?? Part;

			public static PropertyPathStack Create(string part)
			{
				return new PropertyPathStack
				{
					Parent = null,
					Part = part
				};
			}

			public PropertyPathStack Append(string part)
			{
				return new PropertyPathStack
				{
					Parent = this,
					Part = part
				};
			}

			public static PropertyPathStack Append(PropertyPathStack? parent, string part)
			{
				if (parent == null)
					return Create(part);
				return parent.Append(part);
			}

			public bool StartsWithParts(params string[] parts)
			{
				return StartsWithPartsCore(parts).Result;
			}

			private (bool Result, int Next) StartsWithPartsCore(string[] parts)
			{
				if (Parent is not null)
				{
					var (r, n) = Parent.StartsWithPartsCore(parts);
					if (r)
					{
						if (n < parts.Length)
						{
							return (parts[n] == Part, n + 1);
						}
						return (true, n);
					}
					return (false, 0);
				}
				return (parts.Length == 0 || parts[0] == Part, 1);
			}

			public IEnumerator<string> GetEnumerator()
			{
				foreach (var part in Parent ?? Enumerable.Empty<string>())
					yield return part;
				yield return Part;
			}
			IEnumerator IEnumerable.GetEnumerator()
			{
				return GetEnumerator();
			}

			public override string ToString()
			{
				return string.Join(".", this);
			}
		}

		public const string CollectionItemPart = "[]";
		public const string PropertyUnknownPart = "?";

		private static readonly ConcurrentDictionary<Type, PropertyInfo[]> _propertyCache = [];

		private readonly Lock _lock = new();
		private readonly object _root;
		private readonly bool _keepPaths;
		private readonly Action<object?, PropertyPathStack?> _onChanged;
		private readonly Dictionary<object, int> _trackedObjects;
		private readonly ImmutableHashSet<string> _ignoredTopLevelProperties;
		private readonly ConditionalWeakTable<object, PropertyPathStack?> _paths = [];
		private readonly Dictionary<object, Dictionary<string, object?>> _propertyValues;
		private readonly Dictionary<object, object?[]> _collectionValues;

		/// <summary>
		/// Initializes a new instance of <see cref="ChangeTracker"/> class.
		/// </summary>
		/// <param name="root">The object to track recursively.</param>
		/// <param name="onChanged">The callback to call when object is changed.</param>
		/// <exception cref="ArgumentNullException">Thrown if any parameter is <see langword="null"/>.</exception>
		public ChangeTracker(object root, Action onChanged, IEnumerable<string>? ignoredTopLevelProperties = null)
		{
			_root = root ?? throw new ArgumentNullException(nameof(root));
			_keepPaths = false;
			ArgumentNullException.ThrowIfNull(onChanged);
			_onChanged = (o, p) => onChanged();
			_trackedObjects = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
			_ignoredTopLevelProperties = ignoredTopLevelProperties?.ToImmutableHashSet() ?? [];
			_propertyValues = new Dictionary<object, Dictionary<string, object?>>(ReferenceEqualityComparer.Instance);
			_collectionValues = new Dictionary<object, object?[]>(ReferenceEqualityComparer.Instance);

			TrackObject(_root, null);
		}

		/// <summary>
		/// Initializes a new instance of <see cref="ChangeTracker"/> class.
		/// </summary>
		/// <param name="root">The object to track recursively.</param>
		/// <param name="onChanged">The callback to call when object is changed.</param>
		/// <exception cref="ArgumentNullException">Thrown if any parameter is <see langword="null"/>.</exception>
		public ChangeTracker(object root, Action<object?> onChanged, IEnumerable<string>? ignoredTopLevelProperties = null)
		{
			_root = root ?? throw new ArgumentNullException(nameof(root));
			_keepPaths = false;
			ArgumentNullException.ThrowIfNull(onChanged);
			_onChanged = (o, p) => onChanged(o);
			_trackedObjects = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
			_ignoredTopLevelProperties = ignoredTopLevelProperties?.ToImmutableHashSet() ?? [];
			_propertyValues = new Dictionary<object, Dictionary<string, object?>>(ReferenceEqualityComparer.Instance);
			_collectionValues = new Dictionary<object, object?[]>(ReferenceEqualityComparer.Instance);

			TrackObject(_root, null);
		}

		/// <summary>
		/// Initializes a new instance of <see cref="ChangeTracker"/> class.
		/// </summary>
		/// <param name="root">The object to track recursively.</param>
		/// <param name="onChanged">The callback to call when object is changed.</param>
		/// <exception cref="ArgumentNullException">Thrown if any parameter is <see langword="null"/>.</exception>
		public ChangeTracker(object root, Action<object?, PropertyPathStack?> onChanged, IEnumerable<string>? ignoredTopLevelProperties = null)
		{
			_root = root ?? throw new ArgumentNullException(nameof(root));
			_keepPaths = true;
			_onChanged = onChanged ?? throw new ArgumentNullException(nameof(onChanged));
			_trackedObjects = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
			_ignoredTopLevelProperties = ignoredTopLevelProperties?.ToImmutableHashSet() ?? [];
			_propertyValues = new Dictionary<object, Dictionary<string, object?>>(ReferenceEqualityComparer.Instance);
			_collectionValues = new Dictionary<object, object?[]>(ReferenceEqualityComparer.Instance);

			TrackObject(_root, null);
		}

		public void Dispose()
		{
			UntrackObject(_root);

			object?[] trackedArray;
			lock (_lock)
				trackedArray = _trackedObjects.Keys.ToArray();
			foreach (var tracked in trackedArray)
				UntrackObject(tracked);

			lock (_lock)
			{
				_paths.Clear();
				_trackedObjects.Clear();
				_propertyValues.Clear();
				_collectionValues.Clear();
			}
		}

		private void TrackObject(object? obj, PropertyPathStack? path)
		{
			if (obj == null)
				return;

			var type = obj.GetType();
			if (IsIgnoredType(type))
				return;

			lock (_lock)
			{
				if (!_trackedObjects.TryGetValue(obj, out var refCount))
					refCount = 0;
				refCount++;
				_trackedObjects[obj] = refCount;
				if (refCount > 1)
					return;
			}

			_paths.AddOrUpdate(obj, path);

			if (obj is IEnumerable en)
			{
				if (obj is not INotifyCollectionChanged incc)
					return;

				incc.CollectionChanged += OnCollectionChanged;

				var values = en.Cast<object?>().Select(UnwrapCollectionItem).ToArray();

				lock (_lock)
					_collectionValues[obj] = values;

				if (_keepPaths)
					foreach (var value in values)
						TrackObject(value, PropertyPathStack.Append(path, CollectionItemPart));
				else
					foreach (var value in values)
						TrackObject(value, null);
			}
			else
			{
				if (obj is not INotifyPropertyChanged inpc)
					return;

				inpc.PropertyChanged += OnPropertyChanged;

				var properties = _propertyCache.GetOrAdd(type, static t => t
					.GetProperties(BindingFlags.Public | BindingFlags.Instance)
					.Where(p => p.CanRead && !p.GetIndexParameters().Any())
					.ToArray());

				foreach (var prop in properties)
				{
					if (prop.IsDefined(typeof(UntrackedAttribute), true))
						continue;
					if (obj == _root && _ignoredTopLevelProperties.Contains(prop.Name))
						continue;

					var value = prop.GetValue(obj);
					UpdatePropertyValue(obj, prop.Name, value);
					if (_keepPaths)
						TrackObject(value, PropertyPathStack.Append(path, prop.Name));
					else
						TrackObject(value, null);
				}
			}
		}

		private void UntrackObject(object? obj)
		{
			if (obj == null)
				return;

			lock (_lock)
			{
				if (_trackedObjects.TryGetValue(obj, out var refCount))
				{
					refCount--;
					if (refCount == 0)
						_trackedObjects.Remove(obj);
					else
					{
						_trackedObjects[obj] = refCount;
						return;
					}
				}
				else
					return;
			}

			_paths.Remove(obj);

			if (obj is IEnumerable en)
			{
				if (obj is not INotifyCollectionChanged incc)
					return;

				incc.CollectionChanged -= OnCollectionChanged;

				object?[] oldValues;
				lock (_lock)
					oldValues = _collectionValues[en];

				foreach (var item in oldValues)
					UntrackObject(item);
			}
			else
			{
				if (obj is not INotifyPropertyChanged inpc)
					return;

				inpc.PropertyChanged -= OnPropertyChanged;

				object?[]? properties = null;

				lock (_lock)
				{
					if (_propertyValues.TryGetValue(obj, out var props))
						properties = props.Select(p => p.Value).ToArray();
					_propertyValues.Remove(obj);
				}

				if (properties != null)
				{
					foreach (var prop in properties)
					{
						UntrackObject(prop);
					}
				}
			}
		}

		private void UpdatePropertyValue(object obj, string propertyName, object? value)
		{
			lock (_lock)
			{
				if (!_propertyValues.TryGetValue(obj, out var dict))
				{
					dict = new Dictionary<string, object?>();
					_propertyValues[obj] = dict;
				}
				dict[propertyName] = value;
			}
		}

		private bool TryGetPropertyValue(object obj, string propertyName, out object? value)
		{
			lock (_lock)
			{
				if (_propertyValues.TryGetValue(obj, out var dict) && dict.TryGetValue(propertyName, out value))
					return true;
			}
			value = null;
			return false;
		}

		private static object? UnwrapCollectionItem(object? item)
		{
			if (item == null)
				return null;

			// Dictionary-like collections enumerate KeyValuePair<TKey, TValue> items which are value types.
			// Unwrap them so that the values (reference types) can be tracked deeply.
			var type = item.GetType();
			if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
				return item.GetPropertyValue("Value");

			return item;
		}

		private static bool IsIgnoredType(Type type)
		{
			return type.IsPrimitive || type.IsValueType || type == typeof(string);
		}

		private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			PropertyPathStack? path = null;

			if (_keepPaths)
			{
				if (sender is not null)
					_paths.TryGetValue(sender, out path);
				path = PropertyPathStack.Append(path, e.PropertyName ?? PropertyUnknownPart);
			}

			_onChanged(sender, path);

			if (e.PropertyName == null || (sender == _root && _ignoredTopLevelProperties.Contains(e.PropertyName)))
				return;

			var obj = sender;
			var type = obj!.GetType();
			var property = type.GetProperty(e.PropertyName);
			if (property == null)
				return;

			TryGetPropertyValue(obj, e.PropertyName, out var oldValue);
			var newValue = property.GetValue(obj);

			if (!ReferenceEquals(oldValue, newValue))
			{
				UpdatePropertyValue(obj, e.PropertyName, newValue);

				if (oldValue != null)
					UntrackObject(oldValue);

				if (newValue != null)
					TrackObject(newValue, path);
			}
		}

		private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			PropertyPathStack? path = null;

			if (_keepPaths)
			{
				if (sender is not null)
					_paths.TryGetValue(sender, out path);
				path = PropertyPathStack.Append(path, CollectionItemPart);
			}

			_onChanged(sender, path);

			if (sender is not IEnumerable en)
				return;

			if (e.OldItems != null)
			{
				foreach (var item in e.OldItems)
					UntrackObject(UnwrapCollectionItem(item));
			}

			if (e.NewItems != null)
			{
				foreach (var item in e.NewItems)
					TrackObject(UnwrapCollectionItem(item), path);
			}

			var newValues = en.Cast<object?>().Select(UnwrapCollectionItem).ToArray();

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				object?[] oldValues;
				lock (_lock)
					oldValues = _collectionValues[en];

				foreach (var item in oldValues)
					UntrackObject(item);
				foreach (var item in newValues)
					TrackObject(item, path);
			}

			lock (_lock)
				_collectionValues[en] = newValues;
		}
	}
}