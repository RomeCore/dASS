using AsyncLua;
using AsyncLua.Values;
using RCLargeLanguageModels.Embeddings;

namespace LLMDesktopAssistant.Scripting.Lua
{
	/// <summary>
	/// The <c>embedding</c> userdata: an immutable vector with metrics, backed by <see cref="Embedding"/>.
	/// </summary>
	/// <remarks>
	/// The handle wraps the RCLLM value directly, so generation and database lookups cost no conversion;
	/// <c>to_table</c> is the only place a Lua table is built. Nothing in the API writes into the vector,
	/// which is what lets the underlying <see cref="Embedding"/> cache its length and its normalized form.
	/// </remarks>
	public sealed class LuaEmbeddingHandle
	{
		private readonly Embedding _embedding;

		/// <summary>
		/// Wraps an existing embedding without copying its vector.
		/// </summary>
		/// <param name="embedding">The embedding to expose.</param>
		public LuaEmbeddingHandle(Embedding embedding)
		{
			_embedding = embedding ?? throw new ArgumentNullException(nameof(embedding));
		}

		/// <summary>
		/// Gets the number of vector components.
		/// </summary>
		public int Dimensions => _embedding.Dimensions;

		/// <summary>
		/// Gets the L2 length of the vector.
		/// </summary>
		public float Length => _embedding.Length;

		/// <summary>
		/// Gets a value indicating whether the vector length is exactly one.
		/// </summary>
		public bool IsNormalized => _embedding.IsNormalized;

		/// <summary>
		/// Gets a value indicating whether the vector is the zero vector.
		/// </summary>
		public bool IsZero => _embedding.IsZeroVector;

		/// <summary>
		/// Gets the model full name the vector was produced with, or <see langword="null"/> when unknown.
		/// </summary>
		public string? SourceModel => _embedding.SourceModel?.FullName;

		/// <summary>
		/// Gets the wrapped embedding for the Lua API layer.
		/// </summary>
		internal Embedding Value => _embedding;

		/// <summary>
		/// Wraps an embedding into the <c>embedding</c> userdata.
		/// </summary>
		/// <param name="embedding">The embedding to wrap.</param>
		/// <returns>The userdata to hand to Lua.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(Embedding embedding) => Wrap(new LuaEmbeddingHandle(embedding));

		/// <summary>
		/// Wraps an existing handle into the <c>embedding</c> userdata.
		/// </summary>
		/// <param name="handle">The handle to wrap.</param>
		/// <returns>The userdata to hand to Lua.</returns>
		[LuaHidden]
		public static LuaUserData Wrap(LuaEmbeddingHandle handle) => new(handle, "embedding")
		{
			Metatable = UserDataMetatableGenerator.GetOrCreate(typeof(LuaEmbeddingHandle))
		};

		/// <summary>
		/// Materialises the vector as a Lua array.
		/// </summary>
		/// <returns>The vector components, indexed from one.</returns>
		public LuaTable ToTable()
		{
			var table = new LuaTable(_embedding.Dimensions);
			for (int i = 0; i < _embedding.Dimensions; i++)
				table.Set(i + 1, new LuaNumber(_embedding.Vector[i]));

			return table;
		}

		/// <summary>
		/// Returns the normalized embedding, reusing this one when it is already normalized.
		/// </summary>
		/// <returns>The normalized handle.</returns>
		public LuaUserData Normalized() => Wrap(_embedding.Normalized);

		/// <summary>
		/// Computes the cosine similarity between this embedding and another one.
		/// </summary>
		/// <param name="other">The embedding to compare with.</param>
		/// <returns>The cosine in the range [-1, 1].</returns>
		public float Cosine(LuaUserData other) => CosineOf(_embedding, Unwrap(other, "cosine"));

		/// <summary>
		/// Computes the raw dot product between this embedding and another one.
		/// </summary>
		/// <param name="other">The embedding to compare with.</param>
		/// <returns>The dot product.</returns>
		public float Dot(LuaUserData other) => DotOf(_embedding, Unwrap(other, "dot"));

		/// <summary>
		/// Computes the Euclidean distance between this embedding and another one.
		/// </summary>
		/// <param name="other">The embedding to compare with.</param>
		/// <returns>The distance.</returns>
		public float Euclidean(LuaUserData other) => EuclideanOf(_embedding, Unwrap(other, "euclidean"));

		/// <summary>
		/// Computes the Manhattan distance between this embedding and another one.
		/// </summary>
		/// <param name="other">The embedding to compare with.</param>
		/// <returns>The distance.</returns>
		public float Manhattan(LuaUserData other) => ManhattanOf(_embedding, Unwrap(other, "manhattan"));

		/// <summary>
		/// Compares the vectors only: the source model is deliberately ignored, because a vector built
		/// from a table and a generated one of the same values are the same point in the space.
		/// </summary>
		/// <param name="other">The embedding to compare with.</param>
		/// <returns><see langword="true"/> when both vectors have the same dimensions and the same values.</returns>
		public bool Equals(LuaUserData other)
		{
			var otherEmbedding = Unwrap(other, "equals");
			return _embedding.Dimensions == otherEmbedding.Dimensions &&
				_embedding.Vector.SequenceEqual(otherEmbedding.Vector);
		}

		/// <inheritdoc/>
		public override string ToString() =>
			$"embedding: dimensions={_embedding.Dimensions}, model={_embedding.SourceModel?.FullName ?? "unknown"}";

		/// <summary>
		/// Computes the cosine similarity of two vectors, rejecting a dimension mismatch.
		/// </summary>
		/// <remarks>
		/// The dot product of the normalized vectors is the cosine; <see cref="EmbeddingMetrics.CosineSimilarity"/>
		/// is not used because it divides by the product of the element counts instead of the norms.
		/// </remarks>
		/// <param name="first">The first vector.</param>
		/// <param name="second">The second vector.</param>
		/// <returns>The cosine in the range [-1, 1].</returns>
		[LuaHidden]
		internal static float CosineOf(Embedding first, Embedding second)
		{
			ValidateCompatibility(first, second, "cosine");

			// The dot product of two normalized vectors is the cosine of the angle, but the float
			// accumulation can land a hair outside [-1, 1], which a script comparing with 1.0 would see.
			var cosine = EmbeddingMetrics.DotProduct(first.Normalized.Vector.AsSpan(), second.Normalized.Vector.AsSpan());
			return Math.Clamp(cosine, -1f, 1f);
		}

		/// <summary>
		/// Computes the raw dot product of two vectors, rejecting a dimension mismatch.
		/// </summary>
		/// <param name="first">The first vector.</param>
		/// <param name="second">The second vector.</param>
		/// <returns>The dot product.</returns>
		[LuaHidden]
		internal static float DotOf(Embedding first, Embedding second)
		{
			ValidateCompatibility(first, second, "dot");
			return EmbeddingMetrics.DotProduct(first.Vector.AsSpan(), second.Vector.AsSpan());
		}

		/// <summary>
		/// Computes the Euclidean distance between two vectors, rejecting a dimension mismatch.
		/// </summary>
		/// <param name="first">The first vector.</param>
		/// <param name="second">The second vector.</param>
		/// <returns>The distance.</returns>
		[LuaHidden]
		internal static float EuclideanOf(Embedding first, Embedding second)
		{
			ValidateCompatibility(first, second, "euclidean");
			return EmbeddingMetrics.EuclideanDistance(first.Vector.AsSpan(), second.Vector.AsSpan());
		}

		/// <summary>
		/// Computes the Manhattan distance between two vectors, rejecting a dimension mismatch.
		/// </summary>
		/// <param name="first">The first vector.</param>
		/// <param name="second">The second vector.</param>
		/// <returns>The distance.</returns>
		[LuaHidden]
		internal static float ManhattanOf(Embedding first, Embedding second)
		{
			ValidateCompatibility(first, second, "manhattan");
			return EmbeddingMetrics.ManhattanDistance(first.Vector.AsSpan(), second.Vector.AsSpan());
		}

		private static void ValidateCompatibility(Embedding first, Embedding second, string metric)
		{
			if (first.Dimensions != second.Dimensions)
				throw new LuaRuntimeException($"embedding:{metric}(): dimension mismatch ({first.Dimensions} vs {second.Dimensions}).");
		}

		private static Embedding Unwrap(LuaUserData value, string member)
		{
			if (value.Target is LuaEmbeddingHandle handle)
				return handle._embedding;

			throw new LuaRuntimeException($"embedding:{member}(): the argument must be an embedding handle.");
		}
	}
}
