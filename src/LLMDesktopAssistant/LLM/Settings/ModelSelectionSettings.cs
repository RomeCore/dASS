using LLMDesktopAssistant.Utils;

namespace LLMDesktopAssistant.LLM.Settings
{
	/// <summary>
	/// Represents the model selection group of a chat: the chat model, embedding model, and the model of every other role,
	/// keyed by <see cref="ModelRole"/>.
	/// </summary>
	public class ModelSelectionSettings : NotifyPropertyChanged
	{
		/// <summary>
		/// The generic model to use for chat as fallback. Format: "ProviderName$ModelName".
		/// </summary>
		public string ChatModel
		{
			get;
			set => SetProperty(ref field, value);
		} = string.Empty;

		/// <summary>
		/// The model to use for generating embeddings.
		/// </summary>
		public string EmbeddingModel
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
			Models[role] = modelName.ToNullIfWhiteSpace()?.Trim();

		private static ObservableDictionary<ModelRole, string?> CreateModels() =>
			new(Enum.GetValues<ModelRole>().Select(role => KeyValuePair.Create(role, (string?)null)));
	}
}
