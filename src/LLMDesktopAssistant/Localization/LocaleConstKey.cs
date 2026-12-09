using System.ComponentModel;

namespace LLMDesktopAssistant.Localization
{
	public class LocaleConstKey : LocaleKeyBase, IEquatable<LocaleConstKey>
	{
		private readonly string _value;

		public override string? RawValue => _value;

		public override event PropertyChangedEventHandler? PropertyChanged
		{
			add { }
			remove { }
		}

		public LocaleConstKey(string value) : base(value)
		{
			_value = value;
		}

		public static implicit operator string(LocaleConstKey key)
		{
			return key.Value;
		}

		public static implicit operator LocaleConstKey(string key)
		{
			return new(key);
		}

		/// <inheritdoc />
		public bool Equals(LocaleConstKey? other)
		{
			return other is not null && string.Equals(Key, other.Key, StringComparison.Ordinal);
		}

		/// <inheritdoc />
		public override bool Equals(object? obj)
		{
			return Equals(obj as LocaleConstKey);
		}

		/// <inheritdoc />
		public override int GetHashCode()
		{
			return StringComparer.Ordinal.GetHashCode(Key);
		}
	}
}
