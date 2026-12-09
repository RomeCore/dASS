using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Scripting.Lua.Rpc;
using LLMDesktopAssistant.Utils.Rpc;
using Serilog;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for JSON-RPC: the <c>rpc</c> namespace.
	/// </summary>
	/// <remarks>
	/// The namespace is a thin adapter over <see cref="Utils.Rpc"/>: transports come from registered
	/// providers, so this file knows no transport by name and the core knows nothing about Lua.
	/// </remarks>
	[LuaApi(chatScoped: true)]
	public class LuaApiRpc(
		IEnumerable<IRpcTransportProvider> providers,
		IEnumerable<IRpcListenerProvider> listenerProviders,
		LuaRpcHandleRegistry registry,
		LuaRpcServerRegistry serverRegistry,
		IWorkingDirectoryAccessService workingDirectory) : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "rpc";

		/// <inheritdoc/>
		public override string Description => "JSON-RPC 2.0 connections that stay open: request and notification proxies, method routing, and a listening server over stdio or TCP.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.rpc");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.rpc.description");

		/// <inheritdoc />
		public override string? Namespace => "rpc";

		/// <inheritdoc />
		public override string? Manuals => """
			--- rpc - JSON-RPC 2.0 over a long-lived connection

			Speaks JSON-RPC to another process or service and keeps the connection open, so the peer can
			answer later and can also call YOU. That second direction is why a routing table is passed to
			connect: a server asking `workspace/configuration` or `sampling/createMessage` is normal, and a
			client that ignores such a request hangs the server.

			TRANSPORTS: see rpc.transports(); a name that is not in that list cannot be used.
			  stdio - spawns a process and talks over its standard streams
			  tcp   - connects to a listening server; the target is "host:port"
			          (an IPv6 literal goes in brackets: "[::1]:9333")

			A transport that starts nothing has no pid, no exit_code and no stderr; on tcp those
			properties read nil, handle:stderr() returns an empty buffer, and close() closes the
			socket instead of killing a process.

			FUNCTIONS:

			--- rpc.transports() -> array of strings
			  The transport names this platform can open, e.g. {"stdio"}.

			--- async rpc.connect(transport, target, routing, [options]) -> handle, error
			  Opens a connection and returns a handle. A failure returns nil plus the reason; a malformed
			  argument throws.

			  target: for stdio a command line as a string ("srv --json --flag") or an array of arguments
			  {"srv", "--json", "--flag"}; the array is the canonical form. In the string form only the
			  executable is parsed - it is the first token, and a path with spaces needs quotes - while
			  everything after it is handed to the process VERBATIM, so the quoting you write is what the
			  program parses. For tcp the target is "host:port" and the array form is rejected.

			  routing: a table mapping a method name to a handler. Keys are method names as the peer sends
			  them - use ["textDocument/publishDiagnostics"] for names that are not identifiers. One
			  positional element is allowed:
				routing[1] = function(method, params, connection) ... end  -- every method without its own key
			  A named handler is called as function(params, connection); the fallback as
			  function(method, params, connection). The connection is the rpc_handle the message arrived
			  on: the same handle this call returns, or the one :accept() returned for a listener. It is a
			  fresh wrapper each time, so compare it with another handle by `id`, not by identity.

			  The table is read on EVERY message, not copied: assign a key later to subscribe
			  (routing["x"] = function(params) ... end) or clear it to unsubscribe.

			  Return a value to answer a request with a result. Returning nothing answers null. Throw to
			  answer with an error: throwing a table { code = -32601, message = "...", data = {...} } sends
			  exactly that error; anything else becomes -32603 with the thrown text. A request no handler
			  covers is answered -32601 automatically, which is what keeps a peer from waiting forever.

			  options:
			    cwd               string  - working directory of the peer (default: the chat's)
			    env               table   - extra environment variables; 0 value (number) removes one
			    framing           string  - "auto" (default), "content_length" or "lines"
			    stderr                    - nil, a file path, a table or a function (see below)
			    stderr_limit      number  - lines kept by a buffer or table sink (default 1000, 0 = unlimited)
			    invoke_timeout_ms number  - default timeout of a request; absent means none
			    parallel_in       number  - inbound messages of this connection handled at once
			                                (0 or absent = no limit; 1 = strictly in arrival order)
			    parallel_out      number  - requests and notifications in flight at once
			                                (0 or absent = no limit)

			  PARALLELISM: parallel_in caps how many inbound messages of this connection are handled at
			  the same time; at the cap the next message waits for a free slot before its handler starts,
			  so 1 keeps a strict arrival order and the default lets every message start at once, which
			  also means answers may go back out of order. parallel_out caps what this side has in flight:
			  a message waiting for a slot is not written to the peer yet, so a limit of 1 stalls a handler
			  that answers a peer's request by sending another request of its own.

			  FRAMING: `content_length` is the LSP dialect (a Content-Length header block), `lines` is one
			  JSON object per line (the MCP dialect). `auto` detects the dialect from the first message the
			  peer sends - so it is exact for a peer that speaks first, and a client that sends first is
			  assumed to speak content_length until the peer says otherwise. An LSP server ignores anything
			  else, so if the server never speaks first, state the framing explicitly.

			  STDERR is always drained, because a peer whose diagnostic pipe fills up stops answering. Where
			  the lines go:
			    nil        -> a ring buffer on the handle; read it with handle:stderr()
			    "path"     -> appended to a file (relative paths resolve against the chat's working directory)
			    { }        -> appended to the given table as array items, up to stderr_limit lines
			    function   -> called with each line, may be async
			  The first three are free of side effects on the protocol; the callback runs on the drain task,
			  not inside the read loop, so a slow callback delays stderr and not the conversation.

			HANDLE (an rpc_handle userdata):

			  id         number        - process-wide identity of the connection, unique for the app run
			  is_alive   boolean       - false once the peer ended or close() ran
			  exit_code  number or nil - the peer's process exit code, nil while it runs
			  pid        number or nil - the peer's process id, nil for a transport without a process
			  framing    string        - "content_length" or "lines", the dialect actually in use
			  invoke     rpc_invoker   - the request proxy: h.invoke:method(x)
			  notify     rpc_notifier  - the notification proxy: h.notify:method(x)
			  :stderr() -> string, dropped | nil, reason
			  async :close() -> boolean  ends the connection and kills the peer's process tree;
			                             true when it closed it, false when it was already closed

			invoke, notify and close all wait for something, so all of them need await. An unawaited
			notify may also be written after the request that follows it, because the write order is only
			guaranteed within a task. stderr() is synchronous: it reads a buffer.

			REQUESTS AND NOTIFICATIONS ('rpc_invoker' / 'rpc_notifier'):

			  Both proxies take a method name the same three ways, and both drop the proxy from the
			  arguments before the handler sees them:

			  local r = await h.invoke:mymethod({ a = 1 })                      -- asks, then waits for the answer
			  local r = await h.invoke("some.method", { })                      -- the same, for names that are not identifiers
			  local r = await h.invoke:another({ users = table.empty_array() }) -- pass the empty array instead of object

			  await h.notify:mymethod({ a = 1 })               -- sends, then waits only for the write
			  await h.notify("some.method", { })

			  A result is decoded JSON: a table, a string, a number, a boolean or nil for JSON null.

			  An error is a Lua error whose VALUE is a table - use try/catch or pcall:
			    try
			      local r = await h.invoke:mymethod()
			    catch e
			      print(e.code, e.message)   -- e.data holds the payload, if the peer sent any
			    end

			  A timeout is a plain error message, not a table. The connection dying is -32000.

			LIFETIME:

			  A handle owns its connection: nothing is shared between handles, so close() always ends the
			  peer. The chat-scoped registry closes whatever a script forgot when the chat dies, but it
			  cannot reopen it, so a handle kept in store.session across a script reload is still the same
			  live connection - do NOT close it in the script's cleanup block.

			  There is no auto-reconnect. When the peer dies, is_alive turns false, pending requests fail
			  with -32000 and close() reports false; connecting again is a new rpc.connect.

			  WHO HUNG UP: a handle you closed yourself answers invoke with a plain error ("the handle is
			  closed"), while a peer that died answers with the -32000 table. That is the only way to tell
			  "I hung up" from "they hung up".

			  CLOSING FROM INSIDE A HANDLER: the connection ends at once and the handler itself stops at
			  that await, because closing cancels the token the request runs under - nothing after the call
			  runs, and the requester receives -32000. To answer and then hang up, detach the close by
			  calling an async helper without awaiting it, and return the answer normally:
			    local async function hangUp()
			      await task.delay(200)
			      await connection:close()
			    end
			    hangUp()

			  Script loading is synchronous, so `await rpc.connect(...)` at file scope (script addon in scripts/lua/) is impossible.
			  Connect inside a function that is invoked from a tool or a command, or make the first use
			  connect lazily and cache the handle in store.session.

			  Note that empty tables are serialized as OBJECTS, not arrays. If you want an array, use
			  table.empty_array() instead of {}.
			
			EXAMPLES:
			
			  -- A calculator server, with an unrouted-method fallback
			  local h, err = await rpc.connect("stdio", { "calc-server", "--json" }, {
			    add = function(p) return p.a + p.b end,
			    ["system.ping"] = function(p) return "pong" end,
			    function(method, p)
			      print("unrouted:", method)
			      error({ code = -32601, message = "no such method: " .. method })
			    end
			  })
			  if not h then print("connect failed:", err) return end
			
			  print(await h.invoke:add({ a = 2, b = 3 }))
			  await h.notify:client_ready({ version = 1 })
			  print("closed:", await h:close())
			
			  -- Long-lived, survives a script reload
			  local lsp = store.session.get("lsp")
			  if not lsp then
			    lsp = await rpc.connect("stdio", { "typescript-language-server", "--stdio" }, {
			      ["textDocument/publishDiagnostics"] = function(p)
			        store.session.set("diagnostics", p.diagnostics)
			      end,
			      ["workspace/configuration"] = function(p)
			        return {}                                   -- one empty object per requested item
			      end
			    }, { framing = "content_length" })
			    store.session.set("lsp", lsp)
			  end
			
			  -- stderr to a file next to the chat
			  local h2 = await rpc.connect("stdio", "myserver --verbose", {}, { stderr = "rpc-server.log" })
			  print(h2:stderr())   -- nil, "stderr is redirected"
			  await h2:close()

			LISTENING - the same protocol with the other side connecting to you:

			--- rpc.listen_transports() -> array of strings
			  The listener names this platform can bind, e.g. {"tcp"}.

			--- rpc.listen(transport, target, routing, [options]) -> server, error
			  Binds an endpoint and returns a server handle. A failure returns nil plus the reason; a
			  malformed argument throws. Nothing is accepted until :accept() is called - the operating
			  system queues the connections in the meantime.

			  target: "host:port" - "127.0.0.1:9333", "localhost:9333", "[::1]:9333", or "*:9333" for
			  every IPv4 interface. Port 0 asks for an ephemeral one and server.port reports what was
			  bound. A host name is resolved once, while the listener is bound.

			  routing: the same table as rpc.connect, shared by every accepted connection and read on each
			  message - assigning routing["x"] later subscribes every peer. Every accepted connection
			  follows its own parallel_in and parallel_out.

			  options:
			    framing           string  - "auto" (default), "content_length" or "lines"
			    invoke_timeout_ms number  - default timeout of a request sent through an accepted handle
			    backlog           number  - connections the operating system queues before an accept
			    parallel_in       number  - inbound messages of one accepted connection handled at once
			                                (0 or absent = no limit; 1 = strictly in arrival order)
			    parallel_out      number  - requests and notifications in flight on one accepted handle
			                                (0 or absent = no limit)

			  There is no stderr option: a socket peer has no standard error, so handle:stderr() reads an
			  empty buffer.

			SERVER (an rpc_server userdata):

			  address      string  - the bound address
			  port         number  - the bound port
			  is_alive     boolean - false once close() ran
			  connections  number  - accepted connections that are still open

			  async :accept([timeout_ms]) -> handle | nil, reason
			    Waits for one connection and returns it as an ordinary rpc_handle, so invoke, notify,
			    is_alive, pid (nil) and close behave exactly as on a connected handle. Without a timeout
			    it waits for the listener; a closed listener returns nil plus the reason.

			  :close() -> boolean
			    Ends the listener and every connection it accepted; true when this call closed it. The
			    port is free before it returns, so a script can rebind at once; the accepted peers are
			    closed in the background, because a handle's close waits for the peer to end.

			  The listener belongs to the chat: closing the chat closes it. It survives a script reload,
			  so a server created once and kept in store.session is still the same bound port. There is
			  no implicit accept loop: whoever calls :accept() owns the next peer, so a tool that serves
			  one request simply accepts once.

			EXAMPLES:

			  -- Listen and answer method calls, one peer at a time
			  local srv = rpc.listen("tcp", "127.0.0.1:9333", {
			    ping = function(p) return "pong" end,
			    ["tool.call"] = async function(p) return await dass.tool.call(p.name, p.args) end
			  })
			  print("listening on", srv.address, srv.port)

			  while srv.is_alive do
			    local h, err = await srv:accept()
			    if not h then print("accept ended:", err) break end
			    -- h is an ordinary rpc_handle: answer it, invoke it, notify it
			  end

			  -- A one-shot server that waits for a single client
			  local once = rpc.listen("tcp", "127.0.0.1:0", { echo = function(p) return p end })
			  print("connect to port", once.port)
			  local h = await once:accept(30000)
			  if not h then print("nobody came") end
			  once:close()
			""";

		private const int defaultStderrLimit = LuaRpcStandardError.DefaultLimit;

		/// <inheritdoc />
		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["transports"] = new LuaCallbackFunction(Transports);
			ns["listen_transports"] = new LuaCallbackFunction(ListenTransports);
			ns["connect"] = new LuaCallbackFunction(ConnectAsync);
			ns["listen"] = new LuaCallbackFunction(Listen);
			return null;
		}

		private LuaTuple Transports(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = new LuaTable();
			var index = 1;

			foreach (var provider in providers)
				result[index++] = new LuaString(provider.Name);

			return new LuaTuple(result);
		}

		private LuaTuple ListenTransports(LuaCallingContext ctx, LuaValue[] args)
		{
			var result = new LuaTable();
			var index = 1;

			foreach (var provider in listenerProviders)
				result[index++] = new LuaString(provider.Name);

			return new LuaTuple(result);
		}

		private async Task<LuaTuple> ConnectAsync(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 3)
				throw new LuaRuntimeException(
					"rpc.connect(transport, target, routing, [options]): at least 3 arguments expected.");

			if (args[0] is not LuaString transportName)
				throw new LuaRuntimeException("rpc.connect(): the first argument must be a string (transport name).");

			var provider = providers.FirstOrDefault(p =>
				string.Equals(p.Name, transportName.Value, StringComparison.OrdinalIgnoreCase));

			if (provider is null)
			{
				var available = string.Join(", ", providers.Select(p => p.Name));
				throw new LuaRuntimeException(
					$"rpc.connect('{transportName.Value}'): no such transport. Available: {(available.Length == 0 ? "none" : available)}.");
			}

			var (target, arguments, commandLine) = ParseTarget(args[1]);

			if (args[2] is not LuaTable routing)
				throw new LuaRuntimeException("rpc.connect(): the third argument must be a table (method routing).");

			var options = args.Length > 3 && args[3] is LuaTable optionTable ? optionTable : null;

			var directory = ReadDirectory(options);
			var environment = ReadEnvironment(options);
			var framing = ReadFraming(options);
			var stderrLimit = ReadStderrLimit(options);
			var timeout = ReadTimeout(options);
			var concurrency = ReadConcurrency(options, "rpc.connect");

			// Built before connecting: a sink that cannot be created must not leave a process behind.
			var standardError = LuaRpcStandardError.Create(options?.Get("stderr"), stderrLimit, workingDirectory);

			var request = new RpcTransportRequest
			{
				Target = target,
				Arguments = arguments,
				CommandLine = commandLine,
				WorkingDirectory = directory,
				Environment = environment
			};

			Log.Information(
				"Lua rpc.connect: {Transport} '{File}' {Arguments} in {Directory}",
				provider.Name,
				target,
				commandLine ?? string.Join(' ', arguments),
				directory);

			try
			{
				var transport = await provider.ConnectAsync(request, ctx.CancellationToken).ConfigureAwait(false);

				try
				{
					var router = new LuaRpcRouter(routing, ctx);
					var handle = new LuaRpcHandle(
						transport, router, registry, standardError, framing, concurrency, timeout, ctx);
					router.Connection = handle;
					registry.Register(handle);

					Log.Information("Lua rpc.connect: successfully connected '{File}' with ID {Id}", target, handle.Id);

					return new LuaTuple(LuaRpcHandle.Wrap(handle));
				}
				catch
				{
					// The handle owns the transport; without a handle, nothing else will close it.
					await transport.DisposeAsync().ConfigureAwait(false);
					throw;
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return new LuaTuple(LuaNil.Instance, new LuaString(ex.Message));
			}
		}

		private LuaTuple Listen(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 3)
			{
				throw new LuaRuntimeException(
					"rpc.listen(transport, target, routing, [options]): at least 3 arguments expected.");
			}

			if (args[0] is not LuaString transportName)
				throw new LuaRuntimeException("rpc.listen(): the first argument must be a string (listener name).");

			var provider = listenerProviders.FirstOrDefault(p =>
				string.Equals(p.Name, transportName.Value, StringComparison.OrdinalIgnoreCase));

			if (provider is null)
			{
				var available = string.Join(", ", listenerProviders.Select(p => p.Name));
				throw new LuaRuntimeException(
					$"rpc.listen('{transportName.Value}'): no such listener. Available: {(available.Length == 0 ? "none" : available)}.");
			}

			if (args[1] is not LuaString target)
			{
				throw new LuaRuntimeException(
					"rpc.listen(): the second argument must be a string (host:port); a listener starts no process, so there is no argument array.");
			}

			if (args[2] is not LuaTable routing)
				throw new LuaRuntimeException("rpc.listen(): the third argument must be a table (method routing).");

			var options = args.Length > 3 && args[3] is LuaTable optionTable ? optionTable : null;

			var framing = ReadFraming(options);
			var timeout = ReadTimeout(options);
			var backlog = ReadBacklog(options);
			var concurrency = ReadConcurrency(options, "rpc.listen");

			try
			{
				var listener = provider.Listen(new RpcListenRequest { Target = target.Value, Backlog = backlog });

				var server = new LuaRpcServer(
					listener,
					routing,
					registry,
					serverRegistry,
					framing,
					concurrency,
					timeout,
					ctx,
					workingDirectory);

				serverRegistry.Register(server);

				if (Log.IsEnabled(Serilog.Events.LogEventLevel.Information))
				{
					Log.Information(
						"Lua rpc.listen: {Listener} '{Target}' bound to {Address}:{Port}",
						provider.Name,
						target.Value,
						server.Address,
						server.Port);
				}

				return new LuaTuple(LuaRpcServer.Wrap(server));
			}
			catch (LuaRuntimeException)
			{
				throw;
			}
			catch (Exception ex)
			{
				return new LuaTuple(LuaNil.Instance, new LuaString(ex.Message));
			}
		}

		/// <summary>
		/// Reads the target: an executable plus its verbatim command line, or an argument array.
		/// </summary>
		/// <param name="target">The second argument of <c>rpc.connect</c>.</param>
		/// <returns>The executable, the argument array and the raw command line of the string form.</returns>
		private static (string Target, IReadOnlyList<string> Arguments, string? CommandLine) ParseTarget(LuaValue target)
		{
			if (target is LuaString commandLine)
			{
				string executable;
				string arguments;

				try
				{
					(executable, arguments) = RpcCommandLine.SplitExecutable(commandLine.Value);
				}
				catch (FormatException ex)
				{
					throw new LuaRuntimeException($"rpc.connect(): {ex.Message}");
				}

				if (executable.Length == 0)
					throw new LuaRuntimeException("rpc.connect(): the target command line is empty.");

				// Only the executable is parsed: the rest goes to the peer as the caller wrote it.
				return (executable, [], string.IsNullOrWhiteSpace(arguments) ? null : arguments);
			}

			if (target is LuaTable table)
			{
				var parts = new List<string>((int)table.Length);

				for (var i = 1; i <= table.Length; i++)
				{
					if (table.Get(i) is not LuaString part)
					{
						throw new LuaRuntimeException(
							$"rpc.connect(): target[{i}] must be a string; use the array form only for arguments.");
					}

					parts.Add(part.Value);
				}

				if (parts.Count == 0)
					throw new LuaRuntimeException("rpc.connect(): the target array is empty.");

				return (parts[0], parts.Skip(1).ToArray(), null);
			}

			throw new LuaRuntimeException(
				"rpc.connect(): the second argument must be a command line string or an array of arguments.");
		}

		private string ReadDirectory(LuaTable? options)
		{
			return options?.Get("cwd") is LuaString cwd
				? workingDirectory.GetFullPath(cwd.Value)
				: workingDirectory.GetWorkingDirectory();
		}

		private static Dictionary<string, string?> ReadEnvironment(LuaTable? options)
		{
			var result = new Dictionary<string, string?>(StringComparer.Ordinal);

			if (options?.Get("env") is not LuaTable environment)
				return result;

			foreach (var entry in environment.Entries)
			{
				if (entry.Key is not LuaString name || name.Value.Length == 0)
					continue;

				result[name.Value] = entry.Value switch
				{
					LuaString value => value.Value,
					LuaNumber number when (number.Value == 0) => null,
					LuaNumber number => number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
					LuaBoolean flag => flag.Value ? "true" : "false",
					_ => throw new LuaRuntimeException(
						$"rpc.connect(): options.env['{name.Value}'] must be a string, a number, a boolean or nil.")
				};
			}

			return result;
		}

		private static RpcFraming ReadFraming(LuaTable? options)
		{
			if (options?.Get("framing") is not LuaString framing)
				return RpcFraming.Auto;

			return framing.Value.ToLowerInvariant() switch
			{
				"auto" => RpcFraming.Auto,
				"content_length" or "content-length" => RpcFraming.ContentLength,
				"lines" or "line" or "jsonl" => RpcFraming.Lines,
				_ => throw new LuaRuntimeException(
					$"rpc.connect(): options.framing must be 'auto', 'content_length' or 'lines', not '{framing.Value}'.")
			};
		}

		private static int ReadStderrLimit(LuaTable? options)
		{
			if (options?.Get("stderr_limit") is not LuaNumber limit)
				return defaultStderrLimit;

			return limit.Value <= 0 ? 0 : (int)Math.Min(limit.Value, int.MaxValue);
		}

		/// <summary>
		/// Reads the inbound and outbound limits.
		/// </summary>
		/// <param name="options">The options table of the call.</param>
		/// <param name="call">The call name, for the error message.</param>
		/// <returns>The limits, with no limit in a direction the script did not mention.</returns>
		private static RpcConcurrencyLimits ReadConcurrency(LuaTable? options, string call)
			=> new(ReadLimit(options, "parallel_in", call), ReadLimit(options, "parallel_out", call));

		/// <summary>
		/// Reads one limit: a whole number, zero or above, where zero means no limit.
		/// </summary>
		/// <param name="options">The options table of the call.</param>
		/// <param name="name">The option name.</param>
		/// <param name="call">The call name, for the error message.</param>
		private static int ReadLimit(LuaTable? options, string name, string call)
		{
			if (options?.Get(name) is not LuaNumber limit)
				return 0;

			if (limit.Value < 0 || limit.Value != Math.Floor(limit.Value))
			{
				throw new LuaRuntimeException(
					$"{call}(): options.{name} must be a whole number; 0 means no limit.");
			}

			return (int)Math.Min(limit.Value, int.MaxValue);
		}

		private static int ReadBacklog(LuaTable? options)
		{
			if (options?.Get("backlog") is not LuaNumber backlog)
				return 0;

			return backlog.Value <= 0 ? 0 : (int)Math.Min(backlog.Value, int.MaxValue);
		}

		private static TimeSpan? ReadTimeout(LuaTable? options)
		{
			if (options?.Get("invoke_timeout_ms") is not LuaNumber timeout)
				return null;

			if (timeout.Value <= 0)
			{
				throw new LuaRuntimeException(
					"rpc.connect(): options.invoke_timeout_ms must be positive; omit it for no timeout.");
			}

			return TimeSpan.FromMilliseconds(timeout.Value);
		}
	}
}
