using LLMDesktopAssistant.Data.ChatModels;
using LLMDesktopAssistant.LLM.Domain;
using LLMDesktopAssistant.LLM.MVVM.Additional;
using LLMDesktopAssistant.LLM.Services;

namespace LLMDesktopAssistant.Tests.Storage;

/// <summary>
/// Covers the persisted input states: the draft and edit buffer rows, their additional data rows and the
/// collection-driven exit from editing.
/// </summary>
[Collection("Storage")]
public class UserInputStatePersistenceTests
{
	private static ChatStorageTestContext CreateContext() => new();

	[Fact]
	public void Draft_RoundTrips_ThroughItsStateRowAndAdditionalDataRows()
	{
		using var ctx = CreateContext();

		ctx.Chat.UserInputState.Content = "hello";
		ctx.Chat.UserInputState.AdditionalData.Add(new AdditionalMessagePart { ReplacementKey = "progress" });
		ctx.Chat.UserInputState.AdditionalData.Add(new AdditionalMessagePart { ReplacementKey = "temp", IsTemporary = true });

		var draft = Assert.Single(ctx.Database.UserInputStates.Find(state =>
			state.ChatId == ctx.Config.ChatId && state.Kind == UserInputStateKind.Draft));
		Assert.Equal(UserInputStateKind.Draft, draft.Kind);
		Assert.Equal("hello", draft.Content);

		var row = Assert.Single(ctx.Database.AdditionalChatData.Find(data =>
			data.ParentKind == ChatDataParentKind.UserInput && data.ParentId == draft.Id));
		Assert.Equal("progress", row.Data.ReplacementKey);

		var state = ctx.Chat.UserInputState;
		ctx.Service.Reload();

		Assert.Same(state, ctx.Chat.UserInputState);
		Assert.Equal("hello", ctx.Chat.UserInputState.Content);
		var part = Assert.Single(ctx.Chat.UserInputState.AdditionalData);
		Assert.Equal("progress", part.ReplacementKey);
	}

	[Fact]
	public void EditBuffer_RoundTrips_AndIsClearedWhenTheEditedMessageIsReplaced()
	{
		using var ctx = CreateContext();
		ctx.Service.AppendMessage(ChatStorageTestContext.CreateMessage("one"));
		ctx.Service.AppendMessage(ChatStorageTestContext.CreateMessage("two"));

		var target = ctx.Chat.Messages[1];
		var editBuffer = ctx.Chat.EditUserInputState;
		ctx.Chat.BeginEdit(target);
		ctx.Chat.EditUserInputState.Content = "two-edited";
		ctx.Chat.EditUserInputState.AdditionalData.Add(new AdditionalMessagePart { ReplacementKey = "edit-part" });

		Assert.Equal(target.MessageId, ctx.Chat.EditMessageId);
		Assert.Same(target, ctx.Chat.FindEditMessage());

		ctx.Service.Reload();

		Assert.Same(editBuffer, ctx.Chat.EditUserInputState);
		Assert.Equal(target.MessageId, ctx.Chat.EditMessageId);
		Assert.Equal("two-edited", ctx.Chat.EditUserInputState.Content);
		Assert.Single(ctx.Chat.EditUserInputState.AdditionalData);

		ctx.Service.EditMessage(1, ChatStorageTestContext.CreateMessage("two-replaced"));

		Assert.Null(ctx.Chat.EditMessageId);
		Assert.Null(ctx.Chat.FindEditMessage());
		Assert.True(ctx.Chat.EditUserInputState.IsEmpty);

		var editState = ctx.Database.UserInputStates.FindOne(state =>
			state.ChatId == ctx.Config.ChatId && state.Kind == UserInputStateKind.Edit);
		Assert.NotNull(editState);
		Assert.True(string.IsNullOrEmpty(editState!.Content));
		Assert.DoesNotContain(ctx.Database.AdditionalChatData.FindAll(), data =>
			data.ParentKind == ChatDataParentKind.UserInput && data.ParentId == editState.Id);
	}

	[Fact]
	public void FillFromMessage_ClonesRestorableParts_AndCloneDoesNotShareThem()
	{
		var messagePart = new AdditionalMessagePart { ReplacementKey = "kept" };
		var hiddenPart = new AdditionalMessagePart { ReplacementKey = "hidden", IsRestorable = false };
		var message = new UserMessage
		{
			Content = "hello",
			SenderLogin = "tester",
			Visibility = MessageVisibility.Always,
			VisibleTo = [],
			IsVisibleToWhiteList = false,
			AdditionalData = [messagePart, hiddenPart]
		};

		var state = new UserInputState();
		state.FillFromMessage(message);

		var editPart = Assert.Single(state.AdditionalData.OfType<AdditionalMessagePart>());
		Assert.Equal("kept", editPart.ReplacementKey);
		Assert.NotSame(messagePart, editPart);

		var clone = state.Clone();
		var clonePart = Assert.Single(clone.AdditionalData.OfType<AdditionalMessagePart>());
		Assert.Equal("kept", clonePart.ReplacementKey);
		Assert.NotSame(editPart, clonePart);
	}

	[Fact]
	public void UserInputState_IsAnAttachmentHost_AndDisposesRemovedData()
	{
		var state = new UserInputState();
		var part = new AdditionalMessagePart();

		state.AddAttachment(part);
		Assert.Same(part, Assert.Single(state.GetAttachments()));
		Assert.True(state.RemoveAttachment(part));
		Assert.True(part.Disposed);
		Assert.Empty(state.AdditionalData);
	}
}
