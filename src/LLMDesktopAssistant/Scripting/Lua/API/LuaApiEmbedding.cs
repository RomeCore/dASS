using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Embeddings;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Providers;
using LLMDesktopAssistant.Utils;
using RCLargeLanguageModels;
using RCLargeLanguageModels.Embeddings;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for text embeddings: the <c>dass.embedding</c> namespace.
	/// </summary>
	/// <remarks>
	/// Generation uses the chat's effective embedding model, the same one the memory blocks and the
	/// database sector use, so a vector produced here is comparable with the one stored by a database.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiEmbedding(
		IChatSettingsService chatSettings,
		IModelManager modelManager,
		IEmbeddingDatabaseManager databaseManager,
		IWorkingDirectoryAccessService workingDirectory) : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "dass-embedding";

		/// <inheritdoc/>
		public override string Description => "Generates text embeddings, compares them with cosine, dot and distance metrics, and keeps lightweight semantic databases.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.dass-embedding");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.dass-embedding.description");

		/// <inheritdoc/>
		public override string? Namespace => "dass.embedding";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- dass.embedding - text embeddings

			Generates embeddings with the chat's effective embedding model (Settings -> Models ->
			Embedding model), compares them and keeps lightweight semantic databases. A chat
			without a configured embedding model throws for generation and for every database
			operation.

			EMBEDDINGS (userdata "embedding"):

			  e.dimensions      integer    - vector size
			  e.length          number     - L2 length
			  e.is_normalized   boolean    - length is exactly 1.0
			  e.is_zero         boolean    - zero vector
			  e.source_model    string|nil - "Provider$Model" the vector was produced with; nil for
			                                 from_table(...) and for every vector read from a database

			  e:to_table()      -> number[]
			  e:normalized()    -> embedding      - the same handle when already normalized
			  e:cosine(other)   -> number         - cosine similarity in [-1, 1]
			  e:dot(other)      -> number         - raw dot product
			  e:euclidean(other) -> number        - Euclidean distance
			  e:manhattan(other) -> number        - Manhattan distance
			  e:equals(other)   -> boolean        - vector equality; the source model is ignored

			The handle is immutable: there are no mutating methods. A dimension mismatch throws.

			FUNCTIONS:

			--- async dass.embedding.generate(text) -> embedding | nil, error
			  One text, one request. Provider and transport failures return nil plus the reason;
			  an empty text or a missing model throws.

			--- async dass.embedding.generate_batch(texts) -> embedding[] | nil, error
			  One request for the whole array; the results are in the same order as the input.

			--- dass.embedding.from_table(values) -> embedding
			  Builds a handle from an array of finite numbers. No source model is stamped, so
			  source_model is nil; equality compares values only, so an identical vector compares
			  equal no matter where it came from.

			--- dass.embedding.cosine(a, b) / .dot(a, b) / .euclidean(a, b) / .manhattan(a, b)
			  The same metrics as the handle methods, for when the first operand is not a method
			  call target. Both arguments must be embedding handles.

			--- dass.embedding.model() -> string | nil
			  The chat's embedding model name without modifiers ("Provider$Model"), or nil when
			  none is configured. e.source_model and db.model use the same form.

			--- dass.embedding.model_fullname() -> string | nil
			  The chat's embedding model name as configured, modifiers included
			  ("Provider$Model$Mod1,Mod2"), or nil when none is configured.

			DATABASES:

			  A database is one directory and stores texts with their vectors; add() embeds the
			  text with the chat's embedding model.

			  --- async dass.embedding.db_open(name_or_path, [mode]) -> db | nil, error
			    mode = "name" (default): a name must be a single path segment and resolves to the
			    application's embedding store, shared by every chat.
			    mode = "path": the path is resolved against the chat's working directory.
			    Opens or creates the database and fails when the model cannot be resolved.

			  --- dass.embedding.db_exists(name_or_path, [mode]) -> boolean
			  --- dass.embedding.db_list() -> { name, model, count, dimensions }[]
			    Only the named store is listed.
			  --- async dass.embedding.db_drop(name_or_path, [mode]) -> boolean
			    Deletes the directory and invalidates every live handle pointing at it: their next
			    operation throws until the database is opened again.

			DATABASE (userdata "embedding_db"):

			  db.path            string     - absolute directory
			  db.name            string|nil - the name in "name" mode, nil in "path" mode
			  db.count           integer    - live records
			  db.total           integer    - records including deleted ones
			  db.dimensions      integer    - vector size, 0 while empty
			  db.model           string|nil - the model the stored vectors were produced with
			  db.is_model_actual boolean    - the stored model is the model the chat uses now
			  db.is_empty        boolean

			  --- async db:add(text, [metadata]) -> index
			  --- async db:add_batch(entries) -> index[]
			    entries[i] is a string or { text = ..., metadata = ... }. If embedding fails
			    partway through, the records before the failure stay stored. metadata is stored as
				JSON by the application's structured-value converters, so functions, images and
				other supported Lua values survive the round trip.

			  --- async db:search(query, [options]) -> result[]
			    query is a string or an embedding handle.
			    options:
			      limit     = number  (default 10, 0 means every match)
			      min_score = number  - drops results below the score AFTER the limit is applied
			      filter    = function({ text, metadata }) -> boolean, applied before scoring
			      embeddings = boolean - adds result.embedding to every result
			    result = { index, score, text, metadata, embedding? }, best score first.
			    Score is the cosine similarity in [-1, 1].
			    An empty database returns an empty array, not an error.

			  --- async db:get(index) -> { index, text, metadata } | nil
			  --- async db:get_embedding(index) -> embedding | nil
			    The returned vector has no source model, like every vector read from a database.
			  --- async db:entries([options]) -> { index, text, metadata }[]
			    options: offset = 0, limit = 0 (every record). Storage order, deleted records skipped.
			  --- async db:update(index, text, [metadata]) -> new_index
			    Re-embeds the text and tombstones the old record.
			  --- async db:update_metadata(index, [metadata]) -> new_index
			    Keeps the vector and the text, tombstones the old record.
			  --- async db:delete(index) -> boolean
			  --- async db:delete_where(filter) -> count
			  --- async db:update_where(filter, transform) -> count
			    transform receives { text, metadata } and returns a string or
			    { text = ..., metadata = ... }; every match is re-embedded.
			  --- async db:update_metadata_where(filter, transform) -> count
			    transform returns the new metadata only; the text and the vector are kept.
			  --- async db:clear()           - removes every record, tombstones included
			  --- async db:compact()         - rewrites the files, renumbering every index
			  --- async db:rebuild()         - re-embeds every text with the current model; a
			                                  provider failure leaves the database partly rebuilt
			  --- async db:force_actualize() - declares the stored vectors to belong to the current
			                                  model without re-embedding. Use it only when the model
			                                  was renamed and is really the same model.
			  --- db:info() -> table
			    path, name, count, total, tombstones, dimensions, model, current_model,
			    current_model_fullname, is_model_actual.

			MODEL CHANGES:

			  The database remembers the model its vectors were produced with. When the chat's
			  embedding model changes, add() and search() throw until rebuild() re-embeds every
			  stored text or clear() wipes the database. Changing only the modifiers of the same
			  model is not detected; if the vector size changes, add() and search() fail with a
			  dimension mismatch.

			INDEXES:

			  An index is the only identity. update() and update_metadata() return a NEW index and
			  retire the old one; delete() never shifts other indexes; compact() and rebuild()
			  renumber everything, so every index issued before them is dead.

			CALLBACKS:

			  filter, delete_where, update_where and update_metadata_where are plain Lua functions
			  called one item at a time while the database is busy with the operation. Keep them
			  pure: read item.text and item.metadata, return a value, do nothing else.

			  Do not call the same database from inside a callback: it is already held by the
			  operation that is running the callback, so the nested call waits for itself and never
			  returns. Other databases are not affected.

			EXAMPLES:

			  local a = await dass.embedding.generate("the cat sat on the mat")
			  local b = await dass.embedding.generate("a feline rests on a rug")
			  print(a:cosine(b), a:dot(b), a:euclidean(b), a:manhattan(b))

			  local db = await dass.embedding.db_open("notes")
			  await db:add("the cat sat on the mat", { tag = "pets" })
			  await db:add_batch({ "a feline rests on a rug", { text = "dogs bark", metadata = { tag = "pets" } } })

			  local results = await db:search("an animal on a carpet", {
			    limit = 5,
			    min_score = 0.2,
			    filter = function(item) return item.metadata and item.metadata.tag == "pets" end,
			    embeddings = true,
			  })
			  for _, item in ipairs(results) do
			    print(item.index, item.score, item.text)
			  end

			  local stored = await db:get_embedding(results[1].index)
			  print(await stored:cosine(a))

			  db:info()
			  await db:compact()
			""";

		/// <inheritdoc/>
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["generate"] = new LuaCallbackFunction(GenerateAsync);
			ns["generate_batch"] = new LuaCallbackFunction(GenerateBatchAsync);
			ns["from_table"] = new LuaCallbackFunction(FromTable);
			ns["cosine"] = new LuaCallbackFunction(Cosine);
			ns["dot"] = new LuaCallbackFunction(Dot);
			ns["euclidean"] = new LuaCallbackFunction(Euclidean);
			ns["manhattan"] = new LuaCallbackFunction(Manhattan);
			ns["model"] = new LuaCallbackFunction(Model);
			ns["model_fullname"] = new LuaCallbackFunction(ModelFullname);
			ns["db_open"] = new LuaCallbackFunction(DbOpenAsync);
			ns["db_exists"] = new LuaCallbackFunction(DbExists);
			ns["db_list"] = new LuaCallbackFunction(DbList);
			ns["db_drop"] = new LuaCallbackFunction(DbDropAsync);
			return null;
		}

		private async Task<LuaValue[]> GenerateAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.embedding.generate", "text");
			var text = args.Require<string>(0);
			if (string.IsNullOrWhiteSpace(text))
				throw args.Error("argument 1 (text) must be a non-empty string.");

			var model = ResolveModel();

			try
			{
				var result = await model.EmbedAsync(text, cancellationToken: ctx.CancellationToken);
				return [LuaEmbeddingHandle.Wrap(Stamp(result.Embedding, result.Model))];
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return [LuaValue.Nil, new LuaValue(ex.Message)];
			}
		}

		private async Task<LuaValue[]> GenerateBatchAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.embedding.generate_batch", "texts");
			var table = args.Require<LuaTable>(0);
			if (table.Length == 0)
				throw args.Error("argument 1 (texts) must be a non-empty array of strings.");

			var texts = new List<string>(table.Length);
			for (int i = 1; i <= table.Length; i++)
			{
				if (!table.Get(i).TryRead(out string text) || string.IsNullOrWhiteSpace(text))
					throw args.Error($"item {i} must be a non-empty string.");

				texts.Add(text);
			}

			var model = ResolveModel();

			try
			{
				var result = await model.EmbedAsync(texts, cancellationToken: ctx.CancellationToken);

				var embeddings = LuaExtensions.CreateArrayTable();
				for (int i = 0; i < result.Count; i++)
					embeddings.Set(i + 1, LuaEmbeddingHandle.Wrap(Stamp(result[i], result.Model)));

				return [embeddings];
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return [LuaValue.Nil, new LuaValue(ex.Message)];
			}
		}

		private static LuaValue[] FromTable(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "dass.embedding.from_table", "values");
			var table = args.Require<LuaTable>(0);

			var length = table.Length;
			if (length == 0)
				throw args.Error("the array must not be empty.");

			var values = new float[length];
			for (int i = 1; i <= length; i++)
			{
				if (!table.Get(i).TryRead(out double number))
					throw args.Error($"item {i} must be a number.");
				if (double.IsNaN(number) || double.IsInfinity(number))
					throw args.Error($"item {i} must be finite.");

				values[i - 1] = (float)number;
			}

			return [LuaEmbeddingHandle.Wrap(new Embedding(values))];
		}

		private static LuaValue[] Cosine(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (first, second) = ReadPair(rawArgs, "dass.embedding.cosine");
			return [new LuaValue(LuaEmbeddingHandle.CosineOf(first, second))];
		}

		private static LuaValue[] Dot(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (first, second) = ReadPair(rawArgs, "dass.embedding.dot");
			return [new LuaValue(LuaEmbeddingHandle.DotOf(first, second))];
		}

		private static LuaValue[] Euclidean(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (first, second) = ReadPair(rawArgs, "dass.embedding.euclidean");
			return [new LuaValue(LuaEmbeddingHandle.EuclideanOf(first, second))];
		}

		private static LuaValue[] Manhattan(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (first, second) = ReadPair(rawArgs, "dass.embedding.manhattan");
			return [new LuaValue(LuaEmbeddingHandle.ManhattanOf(first, second))];
		}

		private LuaValue[] Model(LuaCallingContext ctx, LuaValue[] args)
		{
			var configured = ConfiguredModelName();
			if (configured is null)
				return [LuaValue.Nil];

			return [new LuaValue(BaseModelName(configured))];
		}

		private LuaValue[] ModelFullname(LuaCallingContext ctx, LuaValue[] args)
		{
			var configured = ConfiguredModelName();
			return [configured is null ? LuaValue.Nil : new LuaValue(configured)];
		}

		private async Task<LuaValue[]> DbOpenAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (path, name) = ResolveDatabase(rawArgs, "dass.embedding.db_open");
			var model = ResolveModel();

			try
			{
				await databaseManager.OpenAsync(path, model, ctx.CancellationToken);

				var handle = new LuaEmbeddingDatabaseHandle(databaseManager, modelManager, chatSettings, path, name);
				return [LuaEmbeddingDatabaseHandle.Wrap(handle)];
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return [LuaValue.Nil, new LuaValue(ex.Message)];
			}
		}

		private LuaValue[] DbExists(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (path, _) = ResolveDatabase(rawArgs, "dass.embedding.db_exists");
			var exists = File.Exists(Path.Combine(path, "metadata.json"));
			return [LuaValue.FromBoolean(exists)];
		}

		private LuaValue[] DbList(LuaCallingContext ctx, LuaValue[] args)
		{
			var table = LuaExtensions.CreateArrayTable();

			if (!Directory.Exists(Directories.EmbeddingDatabases))
				return [table];

			int index = 1;
			foreach (var directory in Directory.EnumerateDirectories(Directories.EmbeddingDatabases).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
			{
				var info = databaseManager.TryReadInfo(directory);
				if (info is null)
					continue;

				table.Set(index++, new LuaTable
				{
					["name"] = new LuaValue(Path.GetFileName(directory)),
					["model"] = new LuaValue(info.Model),
					["count"] = new LuaValue(info.Active),
					["dimensions"] = new LuaValue(info.Dimensions),
				});
			}

			return [table];
		}

		private async Task<LuaValue[]> DbDropAsync(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var (path, _) = ResolveDatabase(rawArgs, "dass.embedding.db_drop");

			try
			{
				var dropped = await databaseManager.DropAsync(path, ctx.CancellationToken);
				return [LuaValue.FromBoolean(dropped)];
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return [LuaValue.Nil, new LuaValue(ex.Message)];
			}
		}

		/// <summary>
		/// Resolves <c>name_or_path</c> and the optional mode into an absolute database directory.
		/// </summary>
		private (string Path, string? Name) ResolveDatabase(LuaValue[] rawArgs, string call)
		{
			var args = new LuaApiArgs(rawArgs, call, "name_or_path", "[mode]");
			var value = args.Require<string>(0);
			if (string.IsNullOrWhiteSpace(value))
				throw args.Error("argument 1 (name_or_path) must be a non-empty string.");

			var mode = args.Optional(1, "name").Trim().ToLowerInvariant();

			if (mode == "name")
			{
				var name = value.Trim();
				if (name is "." or ".." || name.IndexOfAny(['/', '\\']) >= 0 || Path.IsPathRooted(name))
					throw args.Error("the database name must be a single path segment.");

				return (Path.GetFullPath(Path.Combine(Directories.EmbeddingDatabases, name)), name);
			}

			if (mode == "path")
				return (workingDirectory.GetFullPath(value), null);

			throw args.Error("mode must be \"name\" or \"path\".");
		}

		/// <summary>
		/// Resolves the chat's effective embedding model, failing with a Lua-facing message.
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
		/// Returns the modifier-less form the RCLLM descriptor carries.
		/// </summary>
		private static string BaseModelName(string configured)
		{
			if (!ModelReference.TryParse(configured, out var reference))
				throw new LuaRuntimeException($"dass.embedding: the configured embedding model '{configured}' is not a valid model name.");

			return new ModelReference(reference.Provider, reference.ModelId, null).ToString();
		}

		/// <summary>
		/// Stamps the descriptor of the model that produced the vector, so <c>source_model</c> is filled
		/// even for clients that leave it empty.
		/// </summary>
		private static Embedding Stamp(Embedding embedding, LLModelDescriptor descriptor) =>
			new(embedding.Vector, descriptor);

		private static (Embedding First, Embedding Second) ReadPair(LuaValue[] rawArgs, string call)
		{
			var args = new LuaApiArgs(rawArgs, call, "a", "b");
			if (args[0].TryUnwrapUserData() is not LuaEmbeddingHandle firstHandle ||
				args[1].TryUnwrapUserData() is not LuaEmbeddingHandle secondHandle)
			{
				throw args.Error("two embedding handles expected.");
			}

			return (firstHandle.Value, secondHandle.Value);
		}
	}
}
