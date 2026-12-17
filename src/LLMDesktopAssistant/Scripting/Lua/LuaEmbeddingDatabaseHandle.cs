using System.Text.Json;
using System.Text.Json.Nodes;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Embeddings;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Providers;
using LLMDesktopAssistant.StructuredValues.Converters;
using RCLargeLanguageModels;
using RCLargeLanguageModels.Embeddings;
using RCLargeLanguageModels.Embeddings.Database;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The <c>embedding_db</c> userdata: one semantic sector, resolved through the manager on every call.
	/// </summary>
	/// <remarks>
	/// The handle is a key, not an opened sector: every operation asks <see cref="IEmbeddingDatabaseManager"/>
	/// for the sector bound to the chat's current embedding model, so a handle survives another chat (or the
	/// same one) changing the model and never holds a stale in-memory record count over the files.
	/// </remarks>
	public sealed class LuaEmbeddingDatabaseHandle(
		IEmbeddingDatabaseManager manager,
		IModelManager modelManager,
		IChatSettingsService chatSettings,
		string path,
		string? name)
	{
		private const int defaultSearchLimit = 10;

		/// <summary>
		/// Gets the absolute directory of the database.
		/// </summary>
		public string Path => path;

		/// <summary>
		/// Gets the database name in <c>name</c> mode, or <see langword="null"/> for a path-opened database.
		/// </summary>
		public string? Name => name;

		/// <summary>
		/// Gets the number of live records.
		/// </summary>
		public int Count => manager.TryReadInfo(path)?.Active ?? 0;

		/// <summary>
		/// Gets the number of records, deleted ones included.
		/// </summary>
		public int Total => manager.TryReadInfo(path)?.Total ?? 0;

		/// <summary>
		/// Gets the vector size, zero while the database is empty.
		/// </summary>
		public int Dimensions => manager.TryReadInfo(path)?.Dimensions ?? 0;

		/// <summary>
		/// Gets the embedding model the stored vectors were produced with.
		/// </summary>
		public string? Model => manager.TryReadInfo(path)?.Model;

		/// <summary>
		/// Gets a value indicating whether the database holds no live records.
		/// </summary>
		public bool IsEmpty => Count == 0;

		/// <summary>
		/// Gets a value indicating whether the stored model matches the model the chat uses now.
		/// </summary>
		public bool IsModelActual
		{
			get
			{
				var info = manager.TryReadInfo(path);
				return info is not null && info.Model == BaseModelName();
			}
		}

		/// <summary>
		/// Wraps the handle into the <c>embedding_db</c> userdata.
		/// </summary>
		/// <param name="handle">The handle to wrap.</param>
		/// <returns>The userdata to hand to Lua.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(LuaEmbeddingDatabaseHandle handle) => new(handle, "embedding_db")
		{
			Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaEmbeddingDatabaseHandle))
		};

		/// <summary>
		/// Adds one text record, embedding it with the database model.
		/// </summary>
		/// <param name="text">The text to embed and store.</param>
		/// <param name="metadata">The optional JSON payload stored next to the vector.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The index of the new record.</returns>
		public async Task<int> Add(string text, LuaValue metadata = default, CancellationToken cancellationToken = default)
		{
			const string signature = "embedding_db:add(text, [metadata])";
			ValidateText(text, signature);

			var entry = CreateEntry(text, metadata, signature);

			return await manager.ExecuteAsync(path, ResolveModel(), async (sector, token) =>
			{
				await sector.RecordAsync(entry, token);
				return sector.TotalCount - 1;
			}, cancellationToken);
		}

		/// <summary>
		/// Adds several records in one batch, embedding them with the database model.
		/// </summary>
		/// <param name="entries">An array of strings or <c>{ text = ..., metadata = ... }</c> tables.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The indexes of the new records, in the order of the input.</returns>
		/// <remarks>
		/// The sector embeds and appends in batches of 16, so a failure in a later batch leaves the
		/// batches that already succeeded stored; the call still throws and returns no indexes.
		/// </remarks>
		public async Task<LuaTable> AddBatch(LuaTable entries, CancellationToken cancellationToken = default)
		{
			var prepared = ReadEntries(entries);

			return await manager.ExecuteAsync(path, ResolveModel(), async (sector, token) =>
			{
				await sector.RecordRangeAsync(prepared, token);

				var first = sector.TotalCount - prepared.Count;
				var result = new LuaTable(prepared.Count);
				for (int i = 0; i < prepared.Count; i++)
					result.Set(i + 1, new LuaValue(first + i));

				return result;
			}, cancellationToken);
		}

		/// <summary>
		/// Searches the database by text or by an embedding handle.
		/// </summary>
		/// <param name="query">The query text or an embedding handle.</param>
		/// <param name="ctx">The calling context, used to invoke the Lua filter.</param>
		/// <param name="options">Accepts <c>limit</c>, <c>min_score</c>, <c>filter</c> and <c>embeddings</c>.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The matching records, best score first.</returns>
		public async Task<LuaTable> Search(
			LuaValue query,
			LuaCallingContext ctx,
			LuaTable? options = null,
			CancellationToken cancellationToken = default)
		{
			const string signature = "embedding_db:search(query, [options])";

			var embedded = query.Type == LuaType.UserData ? UnwrapEmbedding(query, signature) : null;
			var text = query.TryRead(out string textValue) ? textValue : null;

			if (embedded is null && text is null)
				throw new LuaRuntimeException($"{signature}: the query must be a string or an embedding handle.");
			if (text is not null)
				ValidateText(text, signature);

			var limit = ReadLimit(options);
			var minScore = ReadMinScore(options);
			var filter = ReadFilter(options);
			var includeEmbeddings = ReadFlag(options, "embeddings");

			return await manager.ExecuteAsync(path, ResolveModel(), async (sector, token) =>
			{
				if (sector.Count == 0)
					return LuaExtensions.CreateArrayTable();

				var maxCount = limit <= 0 ? sector.Count : limit;
				Func<SemanticEntry, bool>? predicate = filter is null
					? null
					: entry => EvaluatePredicate(ctx, filter, entry);

				var results = embedded is not null
					? await sector.QueryAsync(embedded.Value, maxCount, predicate, null, checkModel: false, token)
					: await sector.QueryAsync(text!, maxCount, true, predicate, null, token);

				var table = new LuaTable();
				int index = 1;

				foreach (var result in results)
				{
					if (minScore is { } threshold && result.Score < threshold)
						continue;

					var entry = EntryTable(result.Item, result.Index);
					entry["score"] = new LuaValue(result.Score);

					if (includeEmbeddings)
						entry["embedding"] = LuaEmbeddingHandle.Wrap(result.Embedding);

					table.Set(index++, entry);
				}

				return table;
			}, cancellationToken);
		}

		/// <summary>
		/// Reads one live record.
		/// </summary>
		/// <param name="index">The record index.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The record, or <see langword="nil"/> when the index is out of range or deleted.</returns>
		public async Task<LuaValue> Get(int index, CancellationToken cancellationToken = default)
		{
			return await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				if (!IsLive(sector, index))
					return Task.FromResult<LuaValue>(LuaValue.Nil);

				return Task.FromResult<LuaValue>(EntryTable(sector.GetAt(index), index));
			}, cancellationToken);
		}

		/// <summary>
		/// Reads the stored embedding of one live record.
		/// </summary>
		/// <param name="index">The record index.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The embedding handle, or <see langword="nil"/> when the index is out of range or deleted.</returns>
		public async Task<LuaValue> GetEmbedding(int index, CancellationToken cancellationToken = default)
		{
			return await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				if (!IsLive(sector, index))
					return Task.FromResult<LuaValue>(LuaValue.Nil);

				return Task.FromResult<LuaValue>(LuaEmbeddingHandle.Wrap(sector.GetEmbeddingAt(index)));
			}, cancellationToken);
		}

		/// <summary>
		/// Enumerates live records.
		/// </summary>
		/// <param name="options">Accepts <c>offset</c> and <c>limit</c>.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The records with their indexes, in storage order.</returns>
		public async Task<LuaTable> Entries(LuaTable? options = null, CancellationToken cancellationToken = default)
		{
			var offset = ReadInt(options, "offset", 0);
			var limit = ReadInt(options, "limit", 0);

			return await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				var table = new LuaTable();
				int target = 1;
				int taken = 0;

				for (int index = offset; index < sector.TotalCount; index++)
				{
					if (sector.IsDeleted(index))
						continue;
					if (limit > 0 && taken >= limit)
						break;

					table.Set(target++, EntryTable(sector.GetAt(index), index));
					taken++;
				}

				return Task.FromResult(table);
			}, cancellationToken);
		}

		/// <summary>
		/// Replaces a record and re-embeds it, tombstoning the old one.
		/// </summary>
		/// <param name="index">The index of the record to replace.</param>
		/// <param name="text">The new text.</param>
		/// <param name="metadata">The new metadata payload.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The new index of the record.</returns>
		public async Task<int> Update(int index, string text, LuaValue metadata = default, CancellationToken cancellationToken = default)
		{
			const string signature = "embedding_db:update(index, text, [metadata])";
			ValidateText(text, signature);

			var entry = CreateEntry(text, metadata, signature);

			return await manager.ExecuteAsync(path, ResolveModel(), async (sector, token) =>
			{
				await sector.UpdateAsync(index, entry, token);
				return sector.TotalCount - 1;
			}, cancellationToken);
		}

		/// <summary>
		/// Replaces the metadata of a record without recomputing its embedding.
		/// </summary>
		/// <param name="index">The index of the record to change.</param>
		/// <param name="metadata">The new metadata payload.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The new index of the record.</returns>
		public async Task<int> UpdateMetadata(int index, LuaValue metadata = default, CancellationToken cancellationToken = default)
		{
			const string signature = "embedding_db:update_metadata(index, [metadata])";
			var prepared = ToMetadata(metadata, signature);

			return await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				// The sector appends the item with the old vector, so the text must stay the same.
				var current = sector.GetAt(index);
				sector.UpdateMetadataAt(index, new SemanticEntry { Text = current.Text, Metadata = prepared });
				return Task.FromResult(sector.TotalCount - 1);
			}, cancellationToken);
		}

		/// <summary>
		/// Marks a record as deleted.
		/// </summary>
		/// <param name="index">The record index.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns><see langword="true"/> when the record was live and became deleted.</returns>
		public async Task<bool> Delete(int index, CancellationToken cancellationToken = default)
		{
			return await manager.ExecuteAsync(path, ResolveModel(),
				(sector, _) => Task.FromResult(sector.DeleteAt(index)), cancellationToken);
		}

		/// <summary>
		/// Marks every record matching a Lua predicate as deleted.
		/// </summary>
		/// <param name="filter">A synchronous Lua predicate receiving <c>{ text, metadata }</c>.</param>
		/// <param name="ctx">The calling context, used to invoke the predicate.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The number of deleted records.</returns>
		public async Task<int> DeleteWhere(
			LuaFunction filter,
			LuaCallingContext ctx,
			CancellationToken cancellationToken = default)
		{
			return await manager.ExecuteAsync(path, ResolveModel(),
				(sector, _) => Task.FromResult(sector.DeleteWhere(entry => EvaluatePredicate(ctx, filter, entry))),
				cancellationToken);
		}

		/// <summary>
		/// Replaces every record matching a Lua predicate with the result of a Lua transform, re-embedding it.
		/// </summary>
		/// <param name="filter">A synchronous Lua predicate receiving <c>{ text, metadata }</c>.</param>
		/// <param name="transform">A Lua transform returning a string or <c>{ text = ..., metadata = ... }</c>.</param>
		/// <param name="ctx">The calling context, used to invoke the callbacks.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The number of replaced records.</returns>
		public async Task<int> UpdateWhere(
			LuaFunction filter,
			LuaFunction transform,
			LuaCallingContext ctx,
			CancellationToken cancellationToken = default)
		{
			return await manager.ExecuteAsync(path, ResolveModel(), async (sector, token) =>
			{
				return await sector.UpdateWhereAsync(
					entry => EvaluatePredicate(ctx, filter, entry),
					entry => ReadTransformedEntry(ctx, transform, entry),
					token);
			}, cancellationToken);
		}

		/// <summary>
		/// Replaces the metadata of every record matching a Lua predicate, keeping its embedding.
		/// </summary>
		/// <param name="filter">A synchronous Lua predicate receiving <c>{ text, metadata }</c>.</param>
		/// <param name="transform">A Lua transform returning the new metadata.</param>
		/// <param name="ctx">The calling context, used to invoke the callbacks.</param>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>The number of replaced records.</returns>
		public async Task<int> UpdateMetadataWhere(
			LuaFunction filter,
			LuaFunction transform,
			LuaCallingContext ctx,
			CancellationToken cancellationToken = default)
		{
			const string signature = "embedding_db:update_metadata_where(filter, transform)";

			return await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				return Task.FromResult(sector.UpdateMetadataWhere(
					entry => EvaluatePredicate(ctx, filter, entry),
					entry => new SemanticEntry
					{
						Text = entry.Text,
						Metadata = ToMetadata(CallLua(ctx, transform, entry), signature),
					}));
			}, cancellationToken);
		}

		/// <summary>
		/// Deletes every record, tombstones included.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>A task that represents the asynchronous operation.</returns>
		public async Task Clear(CancellationToken cancellationToken = default)
		{
			await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				sector.Clear();
				return Task.FromResult(true);
			}, cancellationToken);
		}

		/// <summary>
		/// Rewrites the files without the deleted records, renumbering every index.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>A task that represents the asynchronous operation.</returns>
		public async Task Compact(CancellationToken cancellationToken = default)
		{
			await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				sector.Compact();
				return Task.FromResult(true);
			}, cancellationToken);
		}

		/// <summary>
		/// Re-embeds every stored text with the chat's current model, renumbering every index.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>A task that represents the asynchronous operation.</returns>
		/// <remarks>
		/// The sector clears its files before re-embedding, so a provider failure in the middle leaves
		/// the database partly rebuilt. This is the price of changing the embedding model.
		/// </remarks>
		public async Task Rebuild(CancellationToken cancellationToken = default)
		{
			await manager.ExecuteAsync(path, ResolveModel(), async (sector, _) =>
			{
				await sector.RebuildWithModelAsync();
				return true;
			}, cancellationToken);
		}

		/// <summary>
		/// Declares the stored vectors to belong to the current model without re-embedding them.
		/// </summary>
		/// <param name="cancellationToken">The cancellation token of the running script.</param>
		/// <returns>A task that represents the asynchronous operation.</returns>
		public async Task ForceActualize(CancellationToken cancellationToken = default)
		{
			await manager.ExecuteAsync(path, ResolveModel(), (sector, _) =>
			{
				sector.ForceActualizeModel();
				return Task.FromResult(true);
			}, cancellationToken);
		}

		/// <summary>
		/// Describes the database without opening it.
		/// </summary>
		/// <returns>The path, name, counts, dimensions and both the stored and the current model names.</returns>
		public LuaTable Info()
		{
			var info = manager.TryReadInfo(path);
			var currentFullName = ConfiguredModelName();
			var currentBaseName = currentFullName is null ? null : BaseModelName(currentFullName);

			return new LuaTable
			{
				["path"] = new LuaValue(path),
				["name"] = name is null ? LuaValue.Nil : new LuaValue(name),
				["count"] = new LuaValue(info?.Active ?? 0),
				["total"] = new LuaValue(info?.Total ?? 0),
				["tombstones"] = new LuaValue(info?.Tombstones ?? 0),
				["dimensions"] = new LuaValue(info?.Dimensions ?? 0),
				["model"] = info?.Model is null ? LuaValue.Nil : new LuaValue(info.Model),
				["current_model"] = currentBaseName is null ? LuaValue.Nil : new LuaValue(currentBaseName),
				["current_model_fullname"] = currentFullName is null ? LuaValue.Nil : new LuaValue(currentFullName),
				["is_model_actual"] = LuaValue.FromBoolean(info is not null && currentBaseName is not null && info.Model == currentBaseName),
			};
		}

		/// <inheritdoc/>
		public override string ToString() => name is null
			? $"embedding_db: {path}"
			: $"embedding_db: {name} ({path})";

		/// <summary>
		/// Resolves the embedding model the chat uses now, failing with a Lua-facing message.
		/// </summary>
		private LLModel ResolveModel()
		{
			var configured = ConfiguredModelName();
			if (configured is null)
				throw new LuaRuntimeException("dass.embedding: the chat has no embedding model configured (Settings -> Models -> Embedding model).");

			try
			{
				return modelManager.GetModel(configured);
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"dass.embedding: the embedding model '{configured}' cannot be resolved: {ex.Message}");
			}
		}

		/// <summary>
		/// Returns the configured model full name with modifiers, or <see langword="null"/> when empty.
		/// </summary>
		private string? ConfiguredModelName()
		{
			var configured = chatSettings.Settings.Models.GetEffectiveSelection().EmbeddingModel;
			return string.IsNullOrWhiteSpace(configured) ? null : configured;
		}

		/// <summary>
		/// Returns the modifier-less form the RCLLM descriptor carries, or <see langword="null"/> when unset.
		/// </summary>
		/// <remarks>
		/// Modifiers are a dASS-side addition: the descriptor and the sector metadata know only
		/// <c>Provider$Model</c>, so that is the only name they can be compared against.
		/// </remarks>
		private string? BaseModelName()
		{
			var configured = ConfiguredModelName();
			return configured is null ? null : BaseModelName(configured);
		}

		private static string BaseModelName(string configured)
		{
			if (!ModelReference.TryParse(configured, out var reference))
				throw new LuaRuntimeException($"dass.embedding: the configured embedding model '{configured}' is not a valid model name.");

			return new ModelReference(reference.Provider, reference.ModelId, null).ToString();
		}

		private static bool IsLive(SemanticSector<SemanticEntry> sector, int index) =>
			index >= 0 && index < sector.TotalCount && !sector.IsDeleted(index);

		private static void ValidateText(string? text, string signature)
		{
			if (string.IsNullOrWhiteSpace(text))
				throw new LuaRuntimeException($"{signature}: the text must be a non-empty string.");
		}

		private static SemanticEntry CreateEntry(string text, LuaValue metadata, string signature) => new()
		{
			Text = text,
			Metadata = ToMetadata(metadata, signature),
		};

		private static List<SemanticEntry> ReadEntries(LuaTable entries)
		{
			const string signature = "embedding_db:add_batch(entries)";

			var length = entries.Length;
			if (length == 0)
				throw new LuaRuntimeException($"{signature}: the array must not be empty.");

			var result = new List<SemanticEntry>(length);
			for (int i = 1; i <= length; i++)
			{
				var value = entries.Get(i);
				if (value.TryRead(out string text))
				{
					ValidateText(text, signature);
					result.Add(new SemanticEntry { Text = text });
					continue;
				}

				if (value.Type == LuaType.Table)
				{
					var entry = value.AsTableUnsafe();
					var entryText = entry.Get("text").TryRead(out string itemText) ? itemText : null;
					ValidateText(entryText, signature);
					result.Add(new SemanticEntry
					{
						Text = entryText!,
						Metadata = ToMetadata(entry.Get("metadata"), signature),
					});
					continue;
				}

				throw new LuaRuntimeException($"{signature}: item {i} must be a string or a {{ text = ..., metadata = ... }} table.");
			}

			return result;
		}

		private static bool EvaluatePredicate(LuaCallingContext ctx, LuaFunction filter, SemanticEntry entry) =>
			CallLua(ctx, filter, entry).ToBoolean();

		private static LuaValue CallLua(LuaCallingContext ctx, LuaFunction function, SemanticEntry entry)
		{
			var result = ctx.Call(function, EntryTable(entry, null));
			return result.Length > 0 ? result[0] : LuaValue.Nil;
		}

		private static SemanticEntry ReadTransformedEntry(LuaCallingContext ctx, LuaFunction transform, SemanticEntry entry)
		{
			const string signature = "embedding_db:update_where(filter, transform)";
			var value = CallLua(ctx, transform, entry);

			if (value.TryRead(out string text))
			{
				ValidateText(text, signature);
				return new SemanticEntry { Text = text };
			}

			if (value.Type == LuaType.Table)
			{
				var table = value.AsTableUnsafe();
				if (table.Get("text").TryRead(out string transformedText))
				{
					ValidateText(transformedText, signature);
					return new SemanticEntry
					{
						Text = transformedText,
						Metadata = ToMetadata(table.Get("metadata"), signature),
					};
				}
			}

			throw new LuaRuntimeException($"{signature}: transform must return a string or a {{ text = ..., metadata = ... }} table.");
		}

		private static LuaEmbeddingHandle UnwrapEmbedding(LuaValue value, string signature)
		{
			if (value.TryUnwrapUserData() is LuaEmbeddingHandle handle)
				return handle;

			throw new LuaRuntimeException($"{signature}: the argument must be an embedding handle.");
		}

		private static LuaTable EntryTable(SemanticEntry entry, int? index)
		{
			var table = new LuaTable
			{
				["text"] = new LuaValue(entry.Text),
				["metadata"] = FromMetadata(entry.Metadata),
			};

			if (index is { } value)
				table["index"] = new LuaValue(value);

			return table;
		}

		/// <summary>
		/// Converts a Lua metadata value to a JSON element through the structured-value converter
		/// registry, which encodes functions and images as marker strings instead of dropping them.
		/// </summary>
		private static JsonElement? ToMetadata(LuaValue value, string signature)
		{
			if (value.IsNil)
				return null;

			try
			{
				var json = value.ToConstNodeValue()?.ToJsonNode();
				if (json is null)
					return null;

				using var document = JsonDocument.Parse(json.ToJsonString());
				return document.RootElement.Clone();
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"{signature}: metadata must be a JSON-serializable value ({ex.Message}).");
			}
		}

		/// <summary>
		/// Converts a stored JSON element back to Lua through the structured-value converter registry,
		/// which revives marker strings into functions and images.
		/// </summary>
		private static LuaValue FromMetadata(JsonElement? metadata)
		{
			if (metadata is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
				return LuaValue.Nil;

			var node = JsonNode.Parse(element.GetRawText());
			return node is null ? LuaValue.Nil : node.ToConstNodeValue().ToLuaValue();
		}

		private static int ReadLimit(LuaTable? options)
		{
			var value = options?.Get("limit") ?? LuaValue.Nil;
			if (!value.TryRead(out double limit))
				return defaultSearchLimit;

			if (limit < 0)
				throw new LuaRuntimeException("embedding_db:search(query, [options]): limit must be zero or positive (zero means every match).");

			return limit == 0 ? 0 : (int)Math.Min(limit, int.MaxValue);
		}

		private static float? ReadMinScore(LuaTable? options)
		{
			var value = options?.Get("min_score") ?? LuaValue.Nil;
			return value.TryRead(out double number) ? (float)number : null;
		}

		private static LuaFunction? ReadFilter(LuaTable? options)
		{
			var value = options?.Get("filter") ?? LuaValue.Nil;
			return value.TryRead<LuaFunction>(out var function) ? function : null;
		}

		private static bool ReadFlag(LuaTable? options, string key)
		{
			var value = options?.Get(key) ?? LuaValue.Nil;
			return value.TryRead(out bool flag) && flag;
		}

		private static int ReadInt(LuaTable? options, string key, int fallback)
		{
			var value = options?.Get(key) ?? LuaValue.Nil;
			return value.TryRead(out double number) ? (int)Math.Max(0, Math.Min(number, int.MaxValue)) : fallback;
		}
	}
}
