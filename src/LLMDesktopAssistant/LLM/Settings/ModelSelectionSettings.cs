using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.Settings
{
	/// <summary>
	/// Represents the model selection group of a chat: the chat model and the model of every other role,
	/// keyed by <see cref="ModelRole"/>.
	/// </summary>
	/// <remarks>
	/// The roles live in one dictionary on purpose: adding a role is one enum member, not a property, an
	/// XML-doc, a change-tracker hop and a binding. A role resolves to <see cref="ChatModel"/> at read time
	/// when its own entry is empty; the stored entries stay empty, so the UI can tell "nothing selected"
	/// from "the same model as the chat".
	/// </remarks>
	public class ModelSelectionSettings : NotifyPropertyChanged
	{
		/// <summary>
		/// The model to use for chat. Format: "ProviderName$ModelName".
		/// </summary>
		public string ChatModel
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// The model of every role except the chat itself; a missing or empty entry resolves to
		/// <see cref="ChatModel"/>.
		/// </summary>
		public ObservableDictionary<ModelRole, string?> Models
		{
			get;
			set => SetProperty(ref field, value);
		} = CreateModels();

		/// <summary>
		/// Resolves the model name of a role, falling back to <see cref="ChatModel"/> when the role has no
		/// model of its own.
		/// </summary>
		/// <param name="role">The role to resolve.</param>
		/// <returns>The model name, or an empty string when neither the role nor the chat model is set.</returns>
		public string Resolve(ModelRole role) => TryGetConfigured(role) ?? ChatModel;

		/// <summary>
		/// Reads the model configured for a role without falling back.
		/// </summary>
		/// <param name="role">The role to read.</param>
		/// <returns>The configured model name, or <see langword="null"/> when the entry is missing or empty.</returns>
		public string? TryGetConfigured(ModelRole role) =>
			Models.TryGetValue(role, out var modelName) && !string.IsNullOrWhiteSpace(modelName)
				? modelName
				: null;

		/// <summary>
		/// Stores the model of a role; an empty value clears the entry and re-enables the fallback to the
		/// chat model.
		/// </summary>
		/// <param name="role">The role to set.</param>
		/// <param name="modelName">The model name, or <see langword="null"/> to clear the entry.</param>
		public void SetModel(ModelRole role, string? modelName) =>
			Models[role] = string.IsNullOrWhiteSpace(modelName) ? null : modelName.Trim();

		private static ObservableDictionary<ModelRole, string?> CreateModels() =>
			new(Enum.GetValues<ModelRole>().Select(role => KeyValuePair.Create(role, (string?)null)));
	}
}
