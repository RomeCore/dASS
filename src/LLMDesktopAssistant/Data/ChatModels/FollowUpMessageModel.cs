using LiteDB;
using LLMDesktopAssistant.LLM.Domain;

namespace LLMDesktopAssistant.Data.ChatModels
{
	/// <summary>
	/// Represents one pending follow-up entry of a chat's follow-up queue.
	/// </summary>
	/// <remarks>
	/// The composed message itself lives in a <see cref="UserInputStateModel"/> row of kind
	/// <see cref="UserInputStateKind.FollowUp"/>; its additional data rows use that state row as their parent.
	/// </remarks>
	public class FollowUpMessageModel
	{
		/// <summary>
		/// Gets or sets the unique identifier of the follow-up entry.
		/// </summary>
		[BsonId]
		public int Id { get; set; }

		/// <summary>
		/// Gets or sets the identifier of the chat that owns the entry.
		/// </summary>
		public int ChatId { get; set; }

		/// <summary>
		/// Gets or sets the position of the entry in the queue.
		/// </summary>
		public int Order { get; set; }

		/// <summary>
		/// Gets or sets the database ID of the state row carrying the composed message.
		/// </summary>
		public int InputStateId { get; set; }

		/// <summary>
		/// Gets or sets the moment the message was queued.
		/// </summary>
		public DateTime CreatedAt { get; set; } = DateTime.Now;

		/// <summary>
		/// Gets or sets the earliest barrier this entry may be injected at.
		/// </summary>
		public FollowUpInjectionLevel Level { get; set; } = FollowUpInjectionLevel.Message;

		/// <summary>
		/// Gets or sets a value indicating whether the entry asked for an answer.
		/// </summary>
		public bool GenerateIntent { get; set; } = true;
	}
}
