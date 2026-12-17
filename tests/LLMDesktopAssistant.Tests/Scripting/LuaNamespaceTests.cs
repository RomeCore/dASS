using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Scripting.Lua;

namespace LLMDesktopAssistant.Tests.Scripting
{
	/// <summary>
	/// The namespace as a tree of its own: the construction state it seals, the two axes it serves, the clone it
	/// hands out, and the ways it shrinks back.
	/// </summary>
	public class LuaNamespaceTests
	{
		private static LuaValue Key(string text) => new(text);

		[Fact]
		public void Root_KeepsTheFaceEmptyAndTurnsLibrariesIntoChildren()
		{
			var manager = new LuaStateManager();
			var root = manager.Root;

			// The face carries only the metatable: every default library is a child, not a value and not a raw entry.
			Assert.Equal(0, root.Table.Count);
			Assert.True(root.Children.ContainsKey("math"));
			root.Store.Get("math").IsNilValue();
			Assert.Equal(LuaNamespace.PlatformOwner, root.Owners[Key("print")]);
		}

		[Fact]
		public void Root_PublishesItsOwnFaceAndTheRawAccessors()
		{
			var manager = new LuaStateManager();

			Assert.Same(manager.Root.Table, manager.Root.Read(Key(LuaVariables.GlobalTable)).Table());
			Assert.IsType<LuaCallbackFunction>(manager.Root.Read(Key("rawset")).Function());
			Assert.IsType<LuaCallbackFunction>(manager.Root.Read(Key("rawget")).Function());
		}

		[Fact]
		public void Child_IsReadThroughItsParent()
		{
			var manager = new LuaStateManager();
			var math = manager.Root.Children["math"];

			Assert.Same(math.Table, manager.Root.Read(Key("math")).Table());
			Assert.Same(manager.Root, math.Parent);
			Assert.Equal("math", math.Path);
		}

		[Fact]
		public void RuntimeWrite_AddsANewKeyButCannotReplaceAPublishedOne()
		{
			var manager = new LuaStateManager();

			manager.Root.Assign(Key("custom"), new LuaValue(1), null);
			Assert.Equal(1.0, manager.Root.Read(Key("custom")).Number());

			// A runtime key is not sealed, so it stays replaceable.
			manager.Root.Assign(Key("custom"), new LuaValue(2), null);
			Assert.Equal(2.0, manager.Root.Read(Key("custom")).Number());

			Assert.Throws<LuaRuntimeException>(() => manager.Root.Assign(Key("print"), new LuaValue(1), null));
		}

		[Fact]
		public void Resolve_DisplacesAPublishedValueWithTheNamespace()
		{
			var manager = new LuaStateManager();
			manager.Root.Publish("git", new LuaValue("value"), "script");

			var git = manager.Root.Resolve("git");

			Assert.True(manager.Root.Children.ContainsKey("git"));
			Assert.Same(git.Table, manager.Root.Read(Key("git")).Table());
			manager.Root.Store.Get("git").IsNilValue();
			Assert.Equal(LuaNamespace.PlatformOwner, manager.Root.Owners[Key("git")]);
		}

		[Fact]
		public void Clone_CopiesTheStructureWithoutSharingIt()
		{
			var manager = new LuaStateManager();
			var clone = manager.Root.Clone();

			Assert.NotSame(manager.Root.Table, clone.Table);
			Assert.NotSame(manager.Root.Store, clone.Store);
			Assert.NotSame(manager.Root.Children["math"].Table, clone.Children["math"].Table);
			Assert.Same(manager.Root.Children["math"].Table, manager.Root.Read(Key("math")).Table());
			Assert.Same(clone.Children["math"].Table, clone.Read(Key("math")).Table());
		}

		[Fact]
		public void Clone_KeepsTheSealAndKeepsItsWritesToItself()
		{
			var manager = new LuaStateManager();
			var clone = manager.Root.Clone();

			Assert.Throws<LuaRuntimeException>(() => clone.Assign(Key("print"), new LuaValue(1), null));

			clone.Assign(Key("probe"), new LuaValue(1), null);
			Assert.Equal(1.0, clone.Read(Key("probe")).Number());
			manager.Root.Read(Key("probe")).IsNilValue();
		}

		[Fact]
		public void Reset_RestoresTheConstructionState()
		{
			var manager = new LuaStateManager();
			manager.Root.Resolve("custom");
			manager.Root.Publish("extra", new LuaValue(1), "script");

			manager.Root.ResetToDefaults();

			Assert.False(manager.Root.Children.ContainsKey("custom"));
			manager.Root.Read(Key("extra")).IsNilValue();
			Assert.True(manager.Root.Children.ContainsKey("math"));
			Assert.Same(manager.Root.Table, manager.Root.Read(Key(LuaVariables.GlobalTable)).Table());
			Assert.IsType<LuaCallbackFunction>(manager.Root.Children["math"].Read(Key("floor")).Function());
		}

		[Fact]
		public void Prune_DropsAnEmptyNamespaceAndDetachesIt()
		{
			var manager = new LuaStateManager();
			var temp = manager.Root.Resolve("temp");

			manager.Root.Prune();

			Assert.False(manager.Root.Children.ContainsKey("temp"));
			Assert.Null(temp.Parent);
		}

		[Fact]
		public void Assign_DuringLoad_OnlyReachesTheTarget()
		{
			var manager = new LuaStateManager();
			var target = manager.Root.Resolve("mine");
			var other = manager.Root.Resolve("other");
			var scope = new LuaLoadScope("script", target, [], [], []);

			manager.Root.BeginLoad(scope);
			try
			{
				target.Assign(Key("ok"), new LuaValue(1), "script");
				Assert.Contains("ok", scope.Written);

				Assert.Throws<LuaRuntimeException>(() => other.Assign(Key("no"), new LuaValue(1), "script"));
				other.Read(Key("no")).IsNilValue();
			}
			finally
			{
				manager.Root.EndLoad();
			}
		}

		[Fact]
		public void AdoptRawWrites_MovesTheFaceIntoTheStore()
		{
			var manager = new LuaStateManager();
			manager.Root.Table.Set("raw", new LuaValue(1));

			var adopted = manager.Root.AdoptRawWrites("script");

			Assert.Equal(["raw"], adopted);
			Assert.Equal(0, manager.Root.Table.Count);
			Assert.Equal(1.0, manager.Root.Read(Key("raw")).Number());
			Assert.Equal("script", manager.Root.Owners[Key("raw")]);
		}

		[Fact]
		public void Enumerate_WalksTheWholeTree()
		{
			var manager = new LuaStateManager();
			var paths = manager.Root.Enumerate().Select(ns => ns.Path).ToList();

			Assert.Contains(string.Empty, paths);
			Assert.Contains("math", paths);
			Assert.Equal(manager.Root.Enumerate().Count(), paths.Distinct().Count());
		}
	}
}
