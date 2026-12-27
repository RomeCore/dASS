using LLMDesktopAssistant.Data.ChatModels;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Tests.Storage;

/// <summary>
/// Covers the persisted follow-up queue: every entry lives in its own row with a state row and additional-data rows.
/// </summary>
[Collection("Storage")]
public class FollowUpQueuePersistenceTests
{
	private static ChatStorageTestContext CreateContext() => new();

	[Fact]
	public void QueuedFollowUp_RoundTrips_ThroughItsOwnRows()
	{
		using var ctx = CreateContext();
		var queue = new FollowUpChatMessageQueueService(ctx.Chat, ctx.Config, ctx.Chat.Services);

		var input = new UserInputState { Content = "queued", SenderLogin = "tester" };
		input.AdditionalData.Add(new AdditionalMessagePart { ReplacementKey = "qpart" });
		queue.Enqueue(input, FollowUpInjectionLevel.Agent, generateIntent: true, canExecuteCommand: true);

		var followUp = Assert.Single(ctx.Database.FollowUpMessages.FindAll());
		Assert.Equal(FollowUpInjectionLevel.Agent, followUp.Level);
		Assert.True(followUp.GenerateIntent);

		var state = ctx.Database.UserInputStates.FindById(followUp.InputStateId);
		Assert.NotNull(state);
		Assert.Equal(UserInputStateKind.FollowUp, state!.Kind);
		Assert.Equal("queued", state.Content);

		var row = Assert.Single(ctx.Database.AdditionalChatData.Find(data =>
			data.ParentKind == ChatDataParentKind.UserInput && data.ParentId == state.Id));
		Assert.Equal("qpart", row.Data.ReplacementKey);

		queue.Dispose();

		// A fresh chat scope loads the queue from the rows.
		var reloaded = new FollowUpChatMessageQueueService(ctx.Chat, ctx.Config, ctx.Chat.Services);
		var entry = Assert.Single(reloaded.Entries);
		Assert.Equal("queued", entry.UserInput.Content);
		Assert.Equal(FollowUpInjectionLevel.Agent, entry.Level);
		Assert.Equal("qpart", Assert.Single(entry.UserInput.AdditionalData).ReplacementKey);
		reloaded.Dispose();
	}

	[Fact]
	public void RemovingFollowUp_DeletesItsRows_AndDisposesItsState()
	{
		using var ctx = CreateContext();
		var queue = new FollowUpChatMessageQueueService(ctx.Chat, ctx.Config, ctx.Chat.Services);

		var input = new UserInputState { Content = "queued", SenderLogin = "tester" };
		input.AdditionalData.Add(new AdditionalMessagePart { ReplacementKey = "qpart" });
		var entry = queue.Enqueue(input, FollowUpInjectionLevel.Message, generateIntent: false,
			canExecuteCommand: true);
		var part = Assert.Single(input.AdditionalData);

		queue.Remove(entry);

		Assert.Empty(queue.Entries);
		Assert.True(part.Disposed);
		Assert.Empty(ctx.Database.FollowUpMessages.FindAll());
		Assert.DoesNotContain(ctx.Database.UserInputStates.FindAll(), state => state.Kind == UserInputStateKind.FollowUp);
		Assert.DoesNotContain(ctx.Database.AdditionalChatData.FindAll(), data =>
			data.ParentKind == ChatDataParentKind.UserInput);
	}

	[Fact]
	public void DefaultLevel_IsPersistedOnTheChat()
	{
		using var ctx = CreateContext();
		var queue = new FollowUpChatMessageQueueService(ctx.Chat, ctx.Config, ctx.Chat.Services);

		queue.DefaultLevel = FollowUpInjectionLevel.Agent;

		Assert.Equal(FollowUpInjectionLevel.Agent, ctx.Chat.FollowUpDefaultLevel);
		Assert.Equal(FollowUpInjectionLevel.Agent, ctx.Model.FollowUpDefaultLevel);
	}
}
