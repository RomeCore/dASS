using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.Agents.Memory
{
	/// <summary>
	/// Provides validation and normalization helpers for memory block names.
	/// </summary>
	public static class MemoryBlockName
	{
		/// <summary>
		/// Determines whether the specified name is a valid memory block name.
		/// </summary>
		public static bool IsValidMemoryBlockName(string name)
		{
			if (string.IsNullOrWhiteSpace(name))
				return false;
			if (name.Length > 64)
				return false;

			char previous = '\0';
			for (int i = 0; i < name.Length; i++)
			{
				char c = name[i];
				if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'z') && c != '-')
					return false;
				if (previous == '-' && c == '-')
					return false;
				previous = c;
			}

			return !name.StartsWith('-') && !name.EndsWith('-');
		}

		/// <summary>
		/// Converts the specified name to a valid memory block name.
		/// </summary>
		public static string ToValidMemoryBlockName(string name)
		{
			name = name.Slugify().Trim().Trim('-');
			return name.Length > 64 ? name[..64] : name;
		}
	}
}
