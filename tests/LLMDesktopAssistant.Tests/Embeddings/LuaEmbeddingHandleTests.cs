using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Scripting.Lua;
using RCLargeLanguageModels;
using RCLargeLanguageModels.Embeddings;

namespace LLMDesktopAssistant.Tests.Embeddings
{
	public class LuaEmbeddingHandleTests
	{
		[Fact]
		public async Task Properties_ExposeDimensionsLengthAndFlags()
		{
			var state = CreateState([3f, 4f]);

			var result = await state.ExecuteAsync(
				"return a.dimensions, a.length, tostring(a.is_normalized), tostring(a.is_zero)");

			Assert.Equal(2.0, Assert.IsType<LuaNumber>(result[0]).Value);
			Assert.Equal(5.0, Assert.IsType<LuaNumber>(result[1]).Value, 5);
			Assert.Equal("false", result[2].ToString());
			Assert.Equal("false", result[3].ToString());
		}

		[Fact]
		public async Task SourceModel_IsExposedWhenKnown()
		{
			var state = CreateState([1f, 0f], new LLModelDescriptor("Alpha$embed"));

			var result = await state.ExecuteAsync("return a.source_model");

			Assert.Equal("Alpha$embed", result[0].ToString());
		}

		[Fact]
		public async Task SourceModel_IsNilForTables()
		{
			var state = CreateState([1f, 0f]);

			var result = await state.ExecuteAsync("return tostring(a.source_model)");

			Assert.Equal("nil", result[0].ToString());
		}

		[Fact]
		public async Task ToTable_RoundTripsTheVector()
		{
			var state = CreateState([1.5f, -2f, 0f]);

			var result = await state.ExecuteAsync("""
				local values = a:to_table()
				return #values, values[1], values[2], values[3]
				""");

			Assert.Equal(3.0, Assert.IsType<LuaNumber>(result[0]).Value);
			Assert.Equal(1.5, Assert.IsType<LuaNumber>(result[1]).Value, 5);
			Assert.Equal(-2.0, Assert.IsType<LuaNumber>(result[2]).Value, 5);
			Assert.Equal(0.0, Assert.IsType<LuaNumber>(result[3]).Value, 5);
		}

		[Fact]
		public async Task Cosine_OfIdenticalVectors_IsOne()
		{
			var state = CreatePairState([3f, 4f], [3f, 4f]);

			var result = await state.ExecuteAsync("return a:cosine(b)");

			Assert.Equal(1.0, Assert.IsType<LuaNumber>(result[0]).Value, 5);
		}

		[Fact]
		public async Task Cosine_OfOrthogonalVectors_IsZero()
		{
			var state = CreatePairState([1f, 0f], [0f, 1f]);

			var result = await state.ExecuteAsync("return a:cosine(b)");

			Assert.Equal(0.0, Assert.IsType<LuaNumber>(result[0]).Value, 5);
		}

		[Fact]
		public async Task RawMetrics_AreExact()
		{
			// a = (1, 2), b = (4, 6): dot = 16, euclidean = 5, manhattan = 7.
			var state = CreatePairState([1f, 2f], [4f, 6f]);

			var result = await state.ExecuteAsync(
				"return a:dot(b), a:euclidean(b), a:manhattan(b)");

			Assert.Equal(16.0, Assert.IsType<LuaNumber>(result[0]).Value, 5);
			Assert.Equal(5.0, Assert.IsType<LuaNumber>(result[1]).Value, 5);
			Assert.Equal(7.0, Assert.IsType<LuaNumber>(result[2]).Value, 5);
		}

		[Fact]
		public async Task Equals_IgnoresTheSourceModel()
		{
			var first = new Embedding([1f, 0f], new LLModelDescriptor("Alpha$embed"));
			var second = new Embedding([1f, 0f], new LLModelDescriptor("Beta$embed"));

			var state = new LuaState().LoadDefaultLibraries();
			state.Globals.Set("a", LuaEmbeddingHandle.Wrap(first));
			state.Globals.Set("b", LuaEmbeddingHandle.Wrap(second));

			var result = await state.ExecuteAsync("return tostring(a:equals(b))");

			Assert.Equal("true", result[0].ToString());
		}

		[Fact]
		public async Task Equals_DifferentVectors_IsFalse()
		{
			var state = CreatePairState([1f, 0f], [0f, 1f]);

			var result = await state.ExecuteAsync("return tostring(a:equals(b))");

			Assert.Equal("false", result[0].ToString());
		}

		[Fact]
		public async Task Equals_DifferentDimensions_IsFalseNotAnError()
		{
			var state = CreatePairState([1f, 0f], [1f, 0f, 0f]);

			var result = await state.ExecuteAsync("return tostring(a:equals(b))");

			Assert.Equal("false", result[0].ToString());
		}

		[Fact]
		public async Task Cosine_DimensionMismatch_Throws()
		{
			var state = CreatePairState([1f, 0f], [1f, 0f, 0f]);

			var result = await state.ExecuteAsync("""
				local ok, err = pcall(function() return a:cosine(b) end)
				return tostring(ok), tostring(err)
				""");

			Assert.Equal("false", result[0].ToString());
			Assert.Contains("dimension mismatch", result[1].ToString());
		}

		[Fact]
		public async Task Metric_NonHandleArgument_Throws()
		{
			var state = CreatePairState([1f, 0f], [1f, 0f]);

			var result = await state.ExecuteAsync("""
				local ok, err = pcall(function() return a:cosine({ 1, 0 }) end)
				return tostring(ok)
				""");

			Assert.Equal("false", result[0].ToString());
		}

		[Fact]
		public async Task Normalized_HasUnitLength()
		{
			var state = CreateState([3f, 4f]);

			var result = await state.ExecuteAsync("""
				local normalized = a:normalized()
				return normalized.length, tostring(normalized.is_normalized), normalized.dimensions
				""");

			Assert.Equal(1.0, Assert.IsType<LuaNumber>(result[0]).Value, 5);
			Assert.Equal("true", result[1].ToString());
			Assert.Equal(2.0, Assert.IsType<LuaNumber>(result[2]).Value);
		}

		private static LuaState CreateState(float[] vector, LLModelDescriptor? sourceModel = null)
		{
			var state = new LuaState().LoadDefaultLibraries();
			var embedding = sourceModel is null ? new Embedding(vector) : new Embedding(vector, sourceModel);
			state.Globals.Set("a", LuaEmbeddingHandle.Wrap(embedding));
			return state;
		}

		private static LuaState CreatePairState(float[] first, float[] second)
		{
			var state = new LuaState().LoadDefaultLibraries();
			state.Globals.Set("a", LuaEmbeddingHandle.Wrap(new Embedding(first)));
			state.Globals.Set("b", LuaEmbeddingHandle.Wrap(new Embedding(second)));
			return state;
		}
	}
}
