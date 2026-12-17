using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Scripting.Lua.Store;

namespace LLMDesktopAssistant.Tests.Scripting
{
	public class LuaStoreTests
	{
		private sealed class TempDirectory : IDisposable
		{
			public TempDirectory()
			{
				Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dass-lua-store-tests", Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(Path);
			}

			public string Path { get; }

			public string File(string name) => System.IO.Path.Combine(Path, name);

			public void Dispose()
			{
				try
				{
					Directory.Delete(Path, recursive: true);
				}
				catch (IOException)
				{
				}
			}
		}

		private static LuaTable Table(params (string Key, LuaValue Value)[] items)
		{
			var table = new LuaTable();
			foreach (var (key, value) in items)
				table[key] = value;
			return table;
		}

		[Fact]
		public void Set_Nil_RemovesTheKey()
		{
			var store = new LuaStore("test", null);
			store.Set("a", new LuaValue(1), null);

			store.Set("a", LuaValue.Nil, null);

			Assert.False(store.Contains("a"));
			Assert.Equal(0, store.Size());
		}

		[Fact]
		public void Set_OnMemoryStore_KeepsTheValueByReference()
		{
			var store = new LuaStore("test", null);
			var value = Table(("n", new LuaValue(1)));

			store.Set("a", value, null);
			value["n"] = new LuaValue(99);

			var stored = store.Get("a").Table();
			Assert.Same(value, stored);
			Assert.Equal(99, stored.Get("n").Number());
		}

		[Fact]
		public void Set_SameValueUnderTwoKeys_Aliases()
		{
			var store = new LuaStore("test", null);
			var value = Table(("n", new LuaValue(1)));

			store.Set("a", value, null);
			store.Set("b", value, null);

			Assert.Equal(store.Get("a"), store.Get("b"));
		}

		[Fact]
		public void GetOrAdd_KeepsTheDefaultByReference()
		{
			var store = new LuaStore("test", null);
			var value = Table(("n", new LuaValue(1)));

			var stored = store.GetOrAdd("a", value, null);
			value["n"] = new LuaValue(2);

			Assert.Same(value, stored.Table());
			Assert.Equal(2, store.Get("a").Table().Get("n").Number());
		}

		[Fact]
		public void Get_ReturnsTheLiveValue()
		{
			var store = new LuaStore("test", null);
			store.Set("a", Table(("n", new LuaValue(1))), null);

			var stored = store.Get("a").Table();
			stored["n"] = new LuaValue(5);

			Assert.Equal(5, store.Get("a").Table().Get("n").Number());
		}

		[Fact]
		public void GetOrAdd_WritesTheDefaultOnce()
		{
			var store = new LuaStore("test", null);

			var first = store.GetOrAdd("a", new LuaValue(7), null);
			var second = store.GetOrAdd("a", new LuaValue(9), null);

			Assert.Equal(7, first.Number());
			Assert.Equal(first, second);
		}

		[Fact]
		public void Move_KeepsIdentity_AndCopyClones()
		{
			var store = new LuaStore("test", null);
			store.Set("a", Table(("n", new LuaValue(1))), null);
			var stored = store.Get("a");

			Assert.True(store.Move("a", "b", null));
			Assert.False(store.Contains("a"));
			Assert.Equal(stored, store.Get("b"));

			Assert.True(store.Copy("b", "c", null));
			Assert.NotEqual(store.Get("b"), store.Get("c"));
		}

		[Fact]
		public void Keys_FiltersByPrefix()
		{
			var store = new LuaStore("test", null);
			store.Set("dnd.character1", new LuaValue(1), null);
			store.Set("dnd.character2", new LuaValue(2), null);
			store.Set("other", new LuaValue(3), null);

			var keys = store.Keys("dnd.");

			Assert.Equal(2, keys.Length);
			Assert.Equal("dnd.character1", keys.Get(1).Str());
			Assert.Equal("dnd.character2", keys.Get(2).Str());
		}

		[Fact]
		public void CyclicTable_IsAcceptedInMemory_AndRaisesOnCopy()
		{
			var store = new LuaStore("test", null);
			var cyclic = new LuaTable();
			cyclic["self"] = cyclic;

			store.Set("a", cyclic, null);
			Assert.Same(cyclic, store.Get("a").Table());

			// The guard belongs to the walk, not to the write: only a copy or a snapshot walks the value.
			Assert.Throws<LuaRuntimeException>(() => store.Copy("a", "b", null));
		}

		[Fact]
		public void CyclicTable_RaisesWhenWrittenToAPersistedStore()
		{
			using var directory = new TempDirectory();
			var store = new LuaStore("test", new LuaFileStoreBackend(directory.File("data.json")));
			var cyclic = new LuaTable();
			cyclic["self"] = cyclic;

			Assert.Throws<LuaRuntimeException>(() => store.Set("a", cyclic, null));
		}

		[Fact]
		public void FileStore_RoundTripsValues()
		{
			using var directory = new TempDirectory();
			var path = directory.File("data.json");

			var store = new LuaStore("test", new LuaFileStoreBackend(path));
			store.Set("number", new LuaValue(42), null);
			store.Set("text", new LuaValue("hello"), null);
			store.Set("nested", Table(("a", new LuaValue(1)), ("b", new LuaValue("two"))), null);

			var reloaded = new LuaStore("test", new LuaFileStoreBackend(path));

			Assert.Equal(42, reloaded.Get("number").Number());
			Assert.Equal("hello", reloaded.Get("text").Str());
			Assert.Equal("two", reloaded.Get("nested").Table().Get("b").Str());
			Assert.Equal(3, reloaded.Size());
		}

		[Fact]
		public void FileStore_SurvivesNonFiniteNumbers()
		{
			using var directory = new TempDirectory();
			var path = directory.File("data.json");

			var store = new LuaStore("test", new LuaFileStoreBackend(path));
			store.Set("nan", new LuaValue(double.NaN), null);
			store.Set("inf", new LuaValue(double.PositiveInfinity), null);
			store.Set("neg", new LuaValue(double.NegativeInfinity), null);

			var json = File.ReadAllText(path);
			Assert.Contains("\"NaN\"", json);
			Assert.Contains("\"Infinity\"", json);

			var reloaded = new LuaStore("test", new LuaFileStoreBackend(path));

			Assert.True(double.IsNaN(reloaded.Get("nan").Number()));
			Assert.True(double.IsPositiveInfinity(reloaded.Get("inf").Number()));
			Assert.True(double.IsNegativeInfinity(reloaded.Get("neg").Number()));
		}

		[Fact]
		public void FileStore_DropsFunctionsWithAWarning_AndKeepsThemLiveUntilReload()
		{
			using var directory = new TempDirectory();
			var path = directory.File("data.json");

			var store = new LuaStore("test", new LuaFileStoreBackend(path));
			var warnings = new List<string>();
			var handler = new LuaCallbackFunction((context, args) => [LuaValue.Nil]);

			store.Set("bad", Table(("handler", handler)), warnings.Add);

			Assert.Single(warnings);
			Assert.Contains("bad.handler", warnings[0]);
			Assert.IsType<LuaCallbackFunction>(store.Get("bad").Table().Get("handler").Function());

			var reloaded = new LuaStore("test", new LuaFileStoreBackend(path));
			Assert.Equal(0, reloaded.Get("bad").Table().Length);
		}

		[Fact]
		public void FileStore_QuarantinesABrokenFile()
		{
			using var directory = new TempDirectory();
			var path = directory.File("data.json");
			File.WriteAllText(path, "{ broken");

			var store = new LuaStore("test", new LuaFileStoreBackend(path));

			Assert.Equal(0, store.Size());
			Assert.Single(Directory.GetFiles(directory.Path, "*.broken"));
			Assert.False(File.Exists(path));
		}

		[Fact]
		public void FileStore_TreatsAnEmptyFileAsAnEmptyStore()
		{
			using var directory = new TempDirectory();
			var path = directory.File("data.json");
			File.WriteAllText(path, string.Empty);

			var store = new LuaStore("test", new LuaFileStoreBackend(path));

			Assert.Equal(0, store.Size());
			Assert.True(File.Exists(path));
		}

		[Fact]
		public void Import_MergesOverExistingKeys_AndExportRoundTrips()
		{
			using var directory = new TempDirectory();
			var sourcePath = directory.File("source.json");
			File.WriteAllText(sourcePath, """{"a": 1, "b": 2}""");

			var store = new LuaStore("test", null);
			store.Set("a", new LuaValue(100), null);
			store.Set("c", new LuaValue(3), null);

			Assert.Equal(2, store.Import(sourcePath, null));
			Assert.Equal(1, store.Get("a").Number());
			Assert.Equal(3, store.Get("c").Number());

			var targetPath = directory.File("target.json");
			Assert.Equal(3, store.Export(targetPath, null));

			var copy = new LuaStore("copy", null);
			Assert.Equal(3, copy.Import(targetPath, null));
			Assert.Equal(2, copy.Get("b").Number());
		}

		[Fact]
		public void FileStore_KeepsALuaFunctionAcrossAReload()
		{
			using var directory = new TempDirectory();
			var state = new LuaState().LoadDefaultLibraries();
			var table = state.Execute("""
				local captured = 41
				return {
					n = 0,
					bump = function(self) self.n = self.n + 1; return self.n end,
					read = function() return captured end
				}
				""").FirstValue().Table();

			var store = new LuaStore("test", new LuaFileStoreBackend(directory.File("store.json")));
			store.Set("counter", table, null);

			// A fresh instance loads the JSON back: the function has to arrive as bytecode, not a string.
			var reopened = new LuaStore("test", new LuaFileStoreBackend(directory.File("store.json")));
			var restored = reopened.Get("counter").Table();
			var bump = Assert.IsType<LuaNativeFunction>(restored.Get("bump").Function());

			var context = state.CreateContext();
			Assert.Equal(1d, bump.Invoke(context, restored).FirstValue().Number());
			Assert.Equal(2d, bump.Invoke(context, restored).FirstValue().Number());

			// A captured local is the one thing the dump leaves behind: the slot is there, the value is not.
			var read = Assert.IsType<LuaNativeFunction>(restored.Get("read").Function());
			read.Invoke(context).FirstValue().IsNilValue();
		}

		[Fact]
		public void Import_DoesNotTouchABrokenSourceFile()
		{
			using var directory = new TempDirectory();
			var sourcePath = directory.File("source.json");
			File.WriteAllText(sourcePath, "{ broken");

			var store = new LuaStore("test", null);

			Assert.ThrowsAny<Exception>(() => store.Import(sourcePath, null));
			Assert.True(File.Exists(sourcePath));
			Assert.Empty(Directory.GetFiles(directory.Path, "*.broken"));
		}
	}
}
