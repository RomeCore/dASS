using System.Text.RegularExpressions;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.LLM.Services;
using LLMDesktopAssistant.LLM.Settings;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils.Files;
using LLMDesktopAssistant.Utils.Patterns;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for filesystem operations: <c>fs.*</c>.
	/// All paths are resolved relative to the chat's working directory.
	/// </summary>
	[LuaApi(chatScoped: true)]
	public class LuaApiFileSystem : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "fs";

		/// <inheritdoc/>
		public override string Description => "Filesystem reads and writes inside the chat's working directory.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.fs");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.fs.description");

		/// <inheritdoc/>
		public override string? Namespace => "fs";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- fs - filesystem operations API

			Provides filesystem access within the chat's working directory.
			All paths are relative to the working directory.

			FUNCTIONS:

			--- fs.workdir()
			  Returns the current working directory as a string.

			--- fs.read(path)
			  Reads a text file and returns its full content as a string.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: string

			--- fs.read_lines(path)
			  Reads a text file and returns lines as an array of strings.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: table - array of strings

			--- fs.read_binary(path)
			  Reads a binary file and returns bytes as an array of numbers (0-255).
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: table - array of integers
			
			--- fs.is_text(path)
			  Checks whether a file is text-only (non-binary).
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: boolean - true when the file is non-binary;
			           false when it is binary or missing
			
			--- fs.is_binary(path)
			  Checks whether a file is binary (contains non-text characters).
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: boolean - true when the file looks binary;
			           false when it is text or missing

			--- fs.write(path, content)
			  Writes text content to a file (overwrites if exists).
			  Parameters:
			    - path: string - path relative to working directory
			    - content: string - text content to write
			  Returns: nil

			--- fs.write_binary(path, bytes)
			  Writes binary content to a file (overwrites if exists).
			  Parameters:
			    - path: string - path relative to working directory
			    - bytes: table - array of integers (0-255)
			  Returns: nil

			--- fs.append(path, content)
			  Appends text content to the end of a file.
			  Parameters:
			    - path: string - path relative to working directory
			    - content: string - text content to append
			  Returns: nil

			--- fs.exists(path)
			  Checks if a file or directory exists.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: boolean

			--- fs.is_file(path)
			  Returns true if the path points to an existing file.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: boolean

			--- fs.is_dir(path)
			  Returns true if the path points to an existing directory.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: boolean

			--- fs.list(path)
			  Lists the contents of a directory.
			  Parameters:
			    - path: string - directory path relative to working directory (default: ".")
			  Returns: table - array of entry names (strings)

			--- fs.info(path)
			  Returns brief information about a file or directory.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: table or nil
			  Result fields:
			    - name: string - file/directory name
			    - path: string - absolute path
			    - is_file: boolean
			    - is_dir: boolean
			    - size: number or nil - file size in bytes, nil for directories
			    - created: number or nil - creation time (UNIX timestamp, UTC), nil if file or directory not exists
			    - modified: number or nil - last write time (UNIX timestamp, UTC)
			    - accessed: number or nil - last access time (UNIX timestamp, UTC)
			
			--- fs.detail(path)
			  Returns detailed information about a file or directory.
			  Opens a file to check if it is binary and count lines. For faster results, use fs.info().
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: table or nil
			  Result fields:
			    - name: string - file/directory name
			    - path: string - absolute path
			    - is_file: boolean
			    - is_dir: boolean
			    - is_binary: boolean or nil - true when the file is binary, nil when directory
			    - line_count: number or nil - number of lines, nil for directories or binary files
			    - size: number or nil - file size in bytes, nil for directories
			    - created: number or nil - creation time (UNIX timestamp, UTC), nil if file or directory not exists
			    - modified: number or nil - last write time (UNIX timestamp, UTC)
			    - accessed: number or nil - last access time (UNIX timestamp, UTC)
			
			--- fs.size(path)
			  Returns the size of a file in bytes.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: number or nil

			--- fs.copy(src, dest)
			  Copies a file or directory.
			  Parameters:
			    - src: string - source path
			    - dest: string - destination path
			  Returns: nil

			--- fs.move(src, dest)
			  Moves/renames a file or directory.
			  Parameters:
			    - src: string - source path
			    - dest: string - destination path
			  Returns: nil

			--- fs.delete(path)
			  Deletes a file.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: nil

			--- fs.delete_dir(path)
			  Deletes a directory and all its contents.
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: nil

			--- fs.create_dir(path)
			  Creates a directory (and any missing parent directories).
			  Parameters:
			    - path: string - path relative to working directory
			  Returns: nil

			--- fs.join(...)
			  Joins path components with the platform separator.
			  Parameters:
			    - ...: string or number - one or more path components
			  Returns: string

			--- fs.dirname(path)
			  Returns the parent directory of the given path.
			  Parameters:
			    - path: string - path
			  Returns: string

			--- fs.basename(path)
			  Returns the file/directory name from a path.
			  Parameters:
			    - path: string - path
			  Returns: string

			--- fs.extname(path)
			  Returns the file extension (with dot).
			  Parameters:
			    - path: string - path
			  Returns: string or empty string

			--- fs.abs(path)
			  Resolves path to an absolute path inside the working directory.
			  Parameters:
			    - path: string - relative path
			  Returns: string or nil if cannot resolve absolute path

			--- fs.replace_separators(path, [separator])
			  Rewrites every '/' and '\' in the path to the given separator.
			  Parameters:
			    - path: string - the path to rewrite
			    - separator: string (optional) - the replacement, any string; nil or
			      omitted means the platform separator ('\' on Windows, '/' elsewhere)
			  Returns: string - the path with every separator replaced, doubles included

			--- fs.glob(pattern, [path], [opts])
			  Finds files and directories by glob pattern.
			  Syntax: *, ?, [...], {...}, **. A leading literal part of the pattern becomes the
			  search root, so an absolute pattern works as well as a relative one.
			  Scanning follows the platform's case rules (case-insensitive on Windows).
			
			  Parameters:
			    - pattern: string - the glob pattern, e.g. "**/*.cs" or "src/**/*.{md,txt}"
			    - path: string (optional) - the starting directory, default ".", i.e. the
			      working directory. An absolute path is allowed.
			    - opts: table (optional) - options:
			        limit: number - maximum entries, 0 for unlimited (default 100)
			        files: boolean - include files (default true)
			        directories: boolean - include directories (default false)
			        ignore: table - names or single-segment patterns to skip; a matching
			          directory is not descended into. The default set covers version control,
			          IDE state, caches and build output (.git, .vs, .idea, node_modules,
			          __pycache__, bin, obj, ...) and any table you pass replaces it - an empty
			          table skips nothing and so includes hidden entries and build output.
			
			  Returns: table - array of entries in file system order. Each entry:
			    - path: string - absolute path, ready for fs.read()
			    - relative: string - path relative to the 'path' argument, so with the default
			      path it is relative to the working directory
			    - name: string - the last segment
			    - is_dir: boolean
			
			  Errors: an invalid pattern or a 'path' that is missing or not a directory raises a
			  runtime error. No matches is not an error and returns an empty table.

			--- fs.grep(pattern, [path], [opts])
			  Searches file contents for a regular expression.

			  Parameters:
			    - pattern: string - the .NET regex pattern, or a literal string when
			      'fixed' is set
			    - path: string (optional) - the starting directory, or a single file;
			      default ".", i.e. the working directory. An absolute path is allowed.
			    - opts: table (optional) - options:
			        include: string - glob selecting the files inside 'path' (default "**/*";
			          "*.cs" stays in one directory). A leading literal part of the include
			          becomes the walk root, as in fs.glob().
			        exclude: table - path globs relative to 'path' whose files are dropped,
			          e.g. { "**/Generated/**" }. Unlike 'ignore', this does not save walking
			          time: it filters after the walk.
			        ignore: table - names or single-segment patterns of directories to skip;
			          a matching directory is not descended into. The default set is the same
			          as fs.glob()'s; an empty table walks everything.
			        ignore_case: boolean - case-insensitive matching (default false)
			        fixed: boolean - treat 'pattern' as a literal (default false)
			        whole_word: boolean - require word boundaries (default false)
			        only_matching: boolean - one entry per regex match instead of one per
			          matching line (default false)
			        before_context / after_context: number - context lines around each
			          match (default 0)
			        max_line_length: number - truncate each returned line, 0 for no
			          truncation (default 2000)
			        max_file_size: number - megabytes, larger files are skipped
			          (default 10, 0 disables the check)
			        limit_files: number - maximum matching files, 0 for unlimited (default 0)
			        limit_lines_per_file: number - maximum matching lines per file,
			          context lines excluded, 0 for unlimited (default 0)
			        timeout: number - milliseconds after which the search is aborted,
			          0 for none (default 0)

			  Returns: files, stats - tuple:
			    1. files: table - array of matched files, in walk order:
			        path: string - absolute path
			        relative: string - path relative to the working directory, ready for
			          fs.read()
			        matches: number - regex matches in the file
			        truncated: boolean - some matching lines were cut by
			          limit_lines_per_file
			        lines: table - array of lines in file order:
			            line: number - 1-based line number
			            text: string - the line text, truncated by max_line_length
			            is_context: boolean - true for a context line, false for a match
			            is_truncated: boolean - the line was cut by max_line_length
			            column: number - 1-based start of the match (matches only)
			            match: string - the matched text (matches only)
			    2. stats: table - counters over the whole search:
			        files: number - files in the result
			        scanned_files: number - files opened, including the skipped ones
			        matches: number - regex matches over every reported file
			        context_lines: number - context lines in the result
			        truncated: boolean - a limit cut the result
			        skipped_binary: number - files that look binary
			        skipped_large: number - files over max_file_size
			        skipped_unreadable: number - files that could not be opened

			  Errors: an invalid regex or glob, a missing 'path', or a timeout raises a
			  runtime error. No matches is not an error and returns empty tables.

			EXAMPLES:

			  -- Read a file
			  local content = fs.read("README.md")
			  print(content)

			  -- List directory
			  for _, name in ipairs(fs.list(".")) do
			    print(name)
			  end

			  -- Check and write
			  if not fs.exists("output") then
			    fs.create_dir("output")
			  end
			  fs.write("output/data.txt", "hello world")

			  -- File info, print size, line count, and modification time in ISO format, local time
			  local info = fs.detail("README.md")
			  print(info.size, info.line_count, datetime.format(datetime.loc(datetime.from_timestamp(info.modified)), "o"))

			  -- Glob every C# file under the working directory
			  for _, e in ipairs(fs.glob("**/*.cs")) do
			    print(e.relative)
			  end
			
			  -- One directory, unlimited, including directories
			  local all = fs.glob("*", "docs", { limit = 0, directories = true })
			
			  -- Search that also walks node_modules and hidden folders
			  local everything = fs.glob("**/*.json", ".", { ignore = {} })
			""";

		private readonly IWorkingDirectoryAccessService _fileAccess;

		public LuaApiFileSystem(IWorkingDirectoryAccessService fileAccess)
		{
			_fileAccess = fileAccess;
		}

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["workdir"] = new LuaCallbackFunction(Workdir);
			ns["read"] = new LuaCallbackFunction(Read);
			ns["read_lines"] = new LuaCallbackFunction(ReadLines);
			ns["read_binary"] = new LuaCallbackFunction(ReadBinary);
			ns["is_text"] = new LuaCallbackFunction(IsText);
			ns["is_binary"] = new LuaCallbackFunction(IsBinary);
			ns["write"] = new LuaCallbackFunction(Write);
			ns["write_binary"] = new LuaCallbackFunction(WriteBinary);
			ns["append"] = new LuaCallbackFunction(Append);
			ns["exists"] = new LuaCallbackFunction(Exists);
			ns["is_file"] = new LuaCallbackFunction(IsFile);
			ns["is_dir"] = new LuaCallbackFunction(IsDir);
			ns["list"] = new LuaCallbackFunction(List);
			ns["info"] = new LuaCallbackFunction(Info);
			ns["detail"] = new LuaCallbackFunction(Detail);
			ns["size"] = new LuaCallbackFunction(Size);
			ns["copy"] = new LuaCallbackFunction(Copy);
			ns["move"] = new LuaCallbackFunction(Move);
			ns["delete"] = new LuaCallbackFunction(Delete);
			ns["delete_dir"] = new LuaCallbackFunction(DeleteDir);
			ns["create_dir"] = new LuaCallbackFunction(CreateDir);
			ns["join"] = new LuaCallbackFunction(Join);
			ns["dirname"] = new LuaCallbackFunction(DirName);
			ns["basename"] = new LuaCallbackFunction(BaseName);
			ns["extname"] = new LuaCallbackFunction(ExtName);
			ns["abs"] = new LuaCallbackFunction(Abs);
			ns["replace_separators"] = new LuaCallbackFunction(ReplaceSeparators);
			ns["glob"] = new LuaCallbackFunction(Glob);
			ns["grep"] = new LuaCallbackFunction(Grep);
			return null;
		}

		private LuaTuple Workdir(LuaCallingContext ctx, LuaValue[] args)
		{
			return new LuaTuple(new LuaString(_fileAccess.GetWorkingDirectory()));
		}

		private LuaTuple Read(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.read(path): at least 1 argument expected.");
			var path = GetPath("fs.read()", args, 0);
			return new LuaTuple(new LuaString(File.ReadAllText(path)));
		}

		private LuaTuple ReadLines(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.read_lines(path): at least 1 argument expected.");
			var path = GetPath("fs.read_lines()", args, 0);
			var lines = File.ReadAllLines(path);
			var result = new LuaTable();
			for (int i = 0; i < lines.Length; i++)
				result[i + 1] = new LuaString(lines[i]);
			return new LuaTuple(result);
		}

		private LuaTuple ReadBinary(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.read_binary(path): at least 1 argument expected.");
			var path = GetPath("fs.read_binary()", args, 0);
			var bytes = File.ReadAllBytes(path);
			var result = new LuaTable();
			for (int i = 0; i < bytes.Length; i++)
				result[i + 1] = new LuaNumber(bytes[i]);
			return new LuaTuple(result);
		}

		private LuaTuple IsText(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.is_text(path): at least 1 argument expected.");
			var path = GetPath("fs.is_text()", args, 0);
			if (!File.Exists(path))
				return new LuaTuple(LuaBoolean.FromBoolean(false));
			return new LuaTuple(LuaBoolean.FromBoolean(!FileUtils.IsBinaryFile(path)));
		}

		private LuaTuple IsBinary(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.is_binary(path): at least 1 argument expected.");
			var path = GetPath("fs.is_binary()", args, 0);
			if (!File.Exists(path))
				return new LuaTuple(LuaBoolean.FromBoolean(false));
			return new LuaTuple(LuaBoolean.FromBoolean(FileUtils.IsBinaryFile(path)));
		}

		private LuaTuple Write(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("fs.write(path, content): at least 2 arguments expected.");
			var path = GetPath("fs.write()", args, 0);
			if (args[1] is not LuaString contentVal)
				throw new LuaRuntimeException("fs.write(): second argument must be a string.");
			File.WriteAllText(path, contentVal.Value);
			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple WriteBinary(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("fs.write_binary(path, bytes): at least 2 arguments expected.");
			var path = GetPath("fs.write_binary()", args, 0);
			if (args[1] is not LuaTable bytesTable)
				throw new LuaRuntimeException("fs.write_binary(): second argument must be a table of bytes.");
			var bytes = new byte[bytesTable.Length];
			for (int i = 0; i < bytesTable.Length; i++)
			{
				if (bytesTable.Get(i + 1) is LuaNumber num)
					bytes[i] = (byte)num.Value;
			}
			File.WriteAllBytes(path, bytes);
			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple Append(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("fs.append(path, content): at least 2 arguments expected.");
			var path = GetPath("fs.append()", args, 0);
			if (args[1] is not LuaString contentVal)
				throw new LuaRuntimeException("fs.append(): second argument must be a string.");
			File.AppendAllText(path, contentVal.Value);
			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple Exists(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.exists(path): at least 1 argument expected.");
			var path = GetPath("fs.exists()", args, 0);
			return new LuaTuple(LuaBoolean.FromBoolean((File.Exists(path) || Directory.Exists(path))));
		}

		private LuaTuple IsFile(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.is_file(path): at least 1 argument expected.");
			var path = GetPath("fs.is_file()", args, 0);
			return new LuaTuple(LuaBoolean.FromBoolean(File.Exists(path)));
		}

		private LuaTuple IsDir(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.is_dir(path): at least 1 argument expected.");
			var path = GetPath("fs.is_dir()", args, 0);
			return new LuaTuple(LuaBoolean.FromBoolean(Directory.Exists(path)));
		}

		private LuaTuple List(LuaCallingContext ctx, LuaValue[] args)
		{
			var path = args.Length > 0 ? GetPath("fs.list()", args, 0) : _fileAccess.GetWorkingDirectory();
			if (!Directory.Exists(path))
				throw new LuaRuntimeException($"fs.list(): directory '{path}' does not exist.");

			var entries = Directory.GetFileSystemEntries(path);
			var result = new LuaTable();
			for (int i = 0; i < entries.Length; i++)
				result[i + 1] = new LuaString(Path.GetFileName(entries[i]));
			return new LuaTuple(result);
		}

		private LuaTuple Info(LuaCallingContext ctx, LuaValue[] args)
		{
			return InfoOrDetail(ctx, args, false);
		}

		private LuaTuple Detail(LuaCallingContext ctx, LuaValue[] args)
		{
			return InfoOrDetail(ctx, args, true);
		}

		private LuaTuple InfoOrDetail(LuaCallingContext ctx, LuaValue[] args, bool detail)
		{
			string call = detail ? "fs.detail(path)" : "fs.info(path)";

			if (args.Length < 1)
				throw new LuaRuntimeException($"{call}: at least 1 argument expected.");
			var path = GetPath(call, args, 0);
			if (path == null)
				return new LuaTuple(LuaNil.Instance);

			var t = new LuaTable();
			t["name"] = new LuaString(Path.GetFileName(path));
			t["path"] = new LuaString(path);
			t["is_file"] = LuaBoolean.FromBoolean(File.Exists(path));
			t["is_dir"] = LuaBoolean.FromBoolean(Directory.Exists(path));

			try
			{
				var info = new FileInfo(path);
				FileSystemInfo fsInfo = info;
				if (info.Exists)
				{
					if (detail)
					{
						var fileMetrics = FileUtils.GetFileMetrics(path);
						t["is_binary"] = LuaBoolean.FromBoolean(fileMetrics.IsBinary);
						t["line_count"] = fileMetrics.LineCount is not null
							? new LuaNumber(fileMetrics.LineCount.Value)
							: LuaNil.Instance;
					}
					t["size"] = new LuaNumber(info.Length);
				}
				else
				{
					var dirInfo = new DirectoryInfo(path);
					fsInfo = dirInfo;
					if (dirInfo.Exists)
					{
						t["size"] = LuaNil.Instance;
					}
				}
				if (fsInfo.Exists)
				{
					t["created"] = new LuaNumber(((DateTimeOffset)fsInfo.CreationTimeUtc).ToUnixTimeSeconds());
					t["modified"] = new LuaNumber(((DateTimeOffset)fsInfo.LastWriteTimeUtc).ToUnixTimeSeconds());
					t["accessed"] = new LuaNumber(((DateTimeOffset)fsInfo.LastAccessTimeUtc).ToUnixTimeSeconds());
				}
			}
			catch
			{
			}

			return new LuaTuple(t);
		}

		private LuaTuple Size(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.size(path): at least 1 argument expected.");
			var path = GetPath("fs.size()", args, 0);
			if (path == null || !File.Exists(path))
				return new LuaTuple(LuaNil.Instance);
			return new LuaTuple(new LuaNumber(new FileInfo(path).Length));
		}

		private LuaTuple Copy(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("fs.copy(src, dest): at least 2 arguments expected.");
			var src = GetPath("fs.copy()", args, 0);
			var dest = GetPath("fs.copy()", args, 1);

			if (Directory.Exists(src))
				CopyDirectoryRecursive(src, dest);
			else
				File.Copy(src, dest, overwrite: true);

			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple Move(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 2)
				throw new LuaRuntimeException("fs.move(src, dest): at least 2 arguments expected.");
			var src = GetPath("fs.move()", args, 0);
			var dest = GetPath("fs.move()", args, 1);

			if (Directory.Exists(src))
				Directory.Move(src, dest);
			else
				File.Move(src, dest, overwrite: true);

			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple Delete(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.delete(path): at least 1 argument expected.");
			var path = GetPath("fs.delete()", args, 0);
			File.Delete(path);
			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple DeleteDir(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.delete_dir(path): at least 1 argument expected.");
			var path = GetPath("fs.delete_dir()", args, 0);
			Directory.Delete(path, recursive: true);
			return new LuaTuple(LuaNil.Instance);
		}

		private LuaTuple CreateDir(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.create_dir(path): at least 1 argument expected.");
			var path = GetPath("fs.create_dir()", args, 0);
			Directory.CreateDirectory(path);
			return new LuaTuple(LuaNil.Instance);
		}

		private static LuaTuple Join(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.join(...): at least 1 argument expected.");
			var parts = new string[args.Length];
			for (int i = 0; i < args.Length; i++)
			{
				if (args[i] is not LuaString s)
					throw new LuaRuntimeException($"fs.join(): argument {i + 1} must be a string or number.");
				parts[i] = s.Value;
			}
			return new LuaTuple(new LuaString(Path.Combine(parts)));
		}

		private static LuaTuple DirName(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.dirname(path): at least 1 argument expected.");
			if (args[0] is not LuaString pathVal)
				throw new LuaRuntimeException("fs.dirname(): first argument must be a string.");
			return new LuaTuple(new LuaString(Path.GetDirectoryName(pathVal.Value) ?? ""));
		}

		private static LuaTuple BaseName(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.basename(path): at least 1 argument expected.");
			if (args[0] is not LuaString pathVal)
				throw new LuaRuntimeException("fs.basename(): first argument must be a string.");
			return new LuaTuple(new LuaString(Path.GetFileName(pathVal.Value)));
		}

		private static LuaTuple ExtName(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.extname(path): at least 1 argument expected.");
			if (args[0] is not LuaString pathVal)
				throw new LuaRuntimeException("fs.extname(): first argument must be a string.");
			return new LuaTuple(new LuaString(Path.GetExtension(pathVal.Value)));
		}

		private LuaTuple Abs(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.abs(path): at least 1 argument expected.");
			var full = GetPath("fs.abs()", args, 0);
			if (full == null)
				return new LuaTuple(LuaNil.Instance);
			return new LuaTuple(new LuaString(full));
		}

		private static LuaTuple ReplaceSeparators(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.replace_separators(path, [separator]): at least 1 argument expected.");
			if (args[0] is not LuaString pathVal)
				throw new LuaRuntimeException("fs.replace_separators(): first argument must be a string (path).");

			var separator = Path.DirectorySeparatorChar.ToString();

			if (args.Length > 1 && args[1] is not LuaNil)
			{
				if (args[1] is not LuaString separatorVal)
					throw new LuaRuntimeException("fs.replace_separators(): second argument must be a string (separator).");

				separator = separatorVal.Value;
			}

			return new LuaTuple(new LuaString(
				pathVal.Value.Replace("/", separator).Replace("\\", separator)));
		}

		private LuaTuple Glob(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.glob(pattern, [path], [opts]): at least 1 argument expected.");

			var pattern = GetString("fs.glob()", args, 0, "pattern");
			var path = args.Length > 1 && args[1] is not LuaNil
				? GetString("fs.glob()", args, 1, "path")
				: ".";

			var limit = 100;
			var files = true;
			var directories = false;
			var ignore = GlobTextSet.DefaultIgnore;

			if (args.Length > 2 && args[2] is not LuaNil)
			{
				if (args[2] is not LuaTable options)
					throw new LuaRuntimeException("fs.glob(): third argument must be a table (options).");

				var limitValue = options.Get("limit");
				if (limitValue is LuaNumber limitNumber)
					limit = (int)limitNumber.Value;
				else if (limitValue is not LuaNil)
					throw new LuaRuntimeException("fs.glob(): 'limit' must be a number.");

				var filesValue = options.Get("files");
				if (filesValue is LuaBoolean filesBoolean)
					files = filesBoolean.Value;
				else if (filesValue is not LuaNil)
					throw new LuaRuntimeException("fs.glob(): 'files' must be a boolean.");

				var directoriesValue = options.Get("directories");
				if (directoriesValue is LuaBoolean directoriesBoolean)
					directories = directoriesBoolean.Value;
				else if (directoriesValue is not LuaNil)
					throw new LuaRuntimeException("fs.glob(): 'directories' must be a boolean.");

				var ignoreValue = options.Get("ignore");
				if (ignoreValue is LuaTable ignoreTable)
				{
					var patterns = new List<string>(ignoreTable.Length);

					for (var i = 1; i <= ignoreTable.Length; i++)
					{
						var value = ignoreTable.Get(i);

						if (value is LuaString ignorePattern)
							patterns.Add(ignorePattern.Value);
						else if (value is not LuaNil)
							throw new LuaRuntimeException("fs.glob(): 'ignore' must be a table of strings.");
					}

					ignore = GlobTextSet.ParseNames(patterns, GlobCase.PlatformDefault);
				}
				else if (ignoreValue is not LuaNil)
					throw new LuaRuntimeException("fs.glob(): 'ignore' must be a table of strings.");
			}

			var start = _fileAccess.GetFullPath(path);

			if (!Directory.Exists(start))
			{
				if (File.Exists(start))
					throw new LuaRuntimeException($"fs.glob(): not a directory: {path}");

				throw new LuaRuntimeException($"fs.glob(): directory does not exist: {path}");
			}

			try
			{
				var search = GlobSearch.From(pattern, start, GlobPathMatcher.DefaultOptions);
				var walkOptions = new GlobWalkOptions
				{
					Files = files,
					Directories = directories,
					Limit = limit,
					Ignore = ignore,
				};

				var result = new LuaTable();
				var index = 1;

				foreach (var entry in GlobWalker.Enumerate(search, walkOptions))
				{
					var item = new LuaTable();
					item["path"] = new LuaString(entry.FullPath);
					item["relative"] = new LuaString(
						Path.GetRelativePath(search.StartingPath, entry.FullPath));
					item["name"] = new LuaString(entry.Name);
					item["is_dir"] = LuaBoolean.FromBoolean(entry.IsDirectory);

					result[index++] = item;
				}

				return new LuaTuple(result);
			}
			catch (GlobException exception)
			{
				throw new LuaRuntimeException(exception.Message);
			}
		}

		private LuaTuple Grep(LuaCallingContext ctx, LuaValue[] args)
		{
			if (args.Length < 1)
				throw new LuaRuntimeException("fs.grep(pattern, [path], [opts]): at least 1 argument expected.");

			const string function = "fs.grep()";

			var pattern = GetString(function, args, 0, "pattern");
			var path = args.Length > 1 && args[1] is not LuaNil
				? GetString(function, args, 1, "path")
				: ".";

			var include = "**/*";
			string[]? exclude = null;
			string[]? ignore = null;
			var ignoreCase = false;
			var fixedStrings = false;
			var wholeWord = false;
			var onlyMatching = false;
			var beforeContext = 0;
			var afterContext = 0;
			var maxLineLength = 2000;
			var maxFileSize = 10;
			var limitFiles = 0;
			var limitLinesPerFile = 0;
			var timeout = 0;

			if (args.Length > 2 && args[2] is not LuaNil)
			{
				if (args[2] is not LuaTable options)
					throw new LuaRuntimeException($"{function}: third argument must be a table (options).");

				include = GetOptionString(function, options, "include", include);
				exclude = GetOptionStrings(function, options, "exclude");
				ignore = GetOptionStrings(function, options, "ignore");
				ignoreCase = GetOptionBoolean(function, options, "ignore_case", ignoreCase);
				fixedStrings = GetOptionBoolean(function, options, "fixed", fixedStrings);
				wholeWord = GetOptionBoolean(function, options, "whole_word", wholeWord);
				onlyMatching = GetOptionBoolean(function, options, "only_matching", onlyMatching);
				beforeContext = GetOptionInteger(function, options, "before_context", beforeContext);
				afterContext = GetOptionInteger(function, options, "after_context", afterContext);
				maxLineLength = GetOptionInteger(function, options, "max_line_length", maxLineLength);
				maxFileSize = GetOptionInteger(function, options, "max_file_size", maxFileSize);
				limitFiles = GetOptionInteger(function, options, "limit_files", limitFiles);
				limitLinesPerFile = GetOptionInteger(function, options, "limit_lines_per_file",
					limitLinesPerFile);
				timeout = GetOptionInteger(function, options, "timeout", timeout);
			}

			try
			{
				var options = new GrepOptions
				{
					Pattern = pattern,
					FixedStrings = fixedStrings,
					WholeWord = wholeWord,
					IgnoreCase = ignoreCase,
					OnlyMatching = onlyMatching,
					BeforeContext = Math.Max(0, beforeContext),
					AfterContext = Math.Max(0, afterContext),
					MaxLineLength = Math.Max(0, maxLineLength),
					MaxFileSizeBytes = Math.Max(0, maxFileSize) * 1024L * 1024L,
					LimitFiles = Math.Max(0, limitFiles),
					LimitLinesPerFile = Math.Max(0, limitLinesPerFile),
					Exclude = exclude is null
						? []
						: [.. exclude.Select(item => GlobPattern.Parse(item, GlobPathMatcher.DefaultOptions))],
					Ignore = ignore is null
						? GlobTextSet.DefaultIgnore
						: GlobTextSet.ParseNames(ignore, GlobCase.PlatformDefault),
				};

				var fullPath = _fileAccess.GetFullPath(path);

				if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
					throw new LuaRuntimeException($"{function}: path does not exist: {path}");

				var workingDirectory = _fileAccess.GetWorkingDirectory();

				using var timeoutSource = timeout > 0
					? new CancellationTokenSource(TimeSpan.FromMilliseconds(timeout))
					: null;

				var token = timeoutSource?.Token ?? CancellationToken.None;

				var result = File.Exists(fullPath)
					? GrepSearch.SearchFile(fullPath, workingDirectory, options, cancellationToken: token)
					: GrepSearch.Search(
						GlobSearch.From(include, fullPath, GlobPathMatcher.DefaultOptions),
						options, workingDirectory, cancellationToken: token);

				return new LuaTuple(BuildGrepFiles(result), BuildGrepStats(result));
			}
			catch (OperationCanceledException) when (timeout > 0)
			{
				throw new LuaRuntimeException($"{function}: timed out after {timeout} ms.");
			}
			catch (RegexMatchTimeoutException)
			{
				throw new LuaRuntimeException($"{function}: the pattern took too long to match (regex timeout).");
			}
			catch (GlobException exception)
			{
				throw new LuaRuntimeException(exception.Message);
			}
			catch (ArgumentException exception)
			{
				throw new LuaRuntimeException($"{function}: invalid pattern: {exception.Message}");
			}
		}

		private static LuaTable BuildGrepFiles(GrepResult result)
		{
			var files = new LuaTable();
			var fileIndex = 1;

			foreach (var file in result.Files)
			{
				var lines = new LuaTable();
				var lineIndex = 1;

				foreach (var line in file.Lines)
				{
					var entry = new LuaTable();
					entry["line"] = new LuaNumber(line.Number);
					entry["text"] = new LuaString(line.Text);
					entry["is_context"] = LuaBoolean.FromBoolean(line.IsContext);
					entry["is_truncated"] = LuaBoolean.FromBoolean(line.IsTruncated);

					if (!line.IsContext)
					{
						if (line.Column is { } column)
							entry["column"] = new LuaNumber(column);

						if (line.Match is { } match)
							entry["match"] = new LuaString(match);
					}

					lines[lineIndex++] = entry;
				}

				var fileTable = new LuaTable();
				fileTable["path"] = new LuaString(file.FullPath);
				fileTable["relative"] = new LuaString(file.RelativePath);
				fileTable["matches"] = new LuaNumber(file.MatchCount);
				fileTable["truncated"] = LuaBoolean.FromBoolean(file.Truncated);
				fileTable["lines"] = lines;

				files[fileIndex++] = fileTable;
			}

			return files;
		}

		private static LuaTable BuildGrepStats(GrepResult result)
		{
			var stats = new LuaTable();
			stats["files"] = new LuaNumber(result.Files.Count);
			stats["scanned_files"] = new LuaNumber(result.ScannedFiles);
			stats["matches"] = new LuaNumber(result.MatchCount);
			stats["context_lines"] = new LuaNumber(result.ContextLineCount);
			stats["truncated"] = LuaBoolean.FromBoolean(result.Truncated);
			stats["skipped_binary"] = new LuaNumber(result.SkippedBinaryFiles);
			stats["skipped_large"] = new LuaNumber(result.SkippedLargeFiles);
			stats["skipped_unreadable"] = new LuaNumber(result.UnreadableFiles);
			return stats;
		}

		private static string GetOptionString(string function, LuaTable options, string name, string fallback)
		{
			var value = options.Get(name);

			return value switch
			{
				LuaNil => fallback,
				LuaString text => text.Value,
				_ => throw new LuaRuntimeException($"{function}: '{name}' must be a string."),
			};
		}

		private static bool GetOptionBoolean(string function, LuaTable options, string name, bool fallback)
		{
			var value = options.Get(name);

			return value switch
			{
				LuaNil => fallback,
				LuaBoolean flag => flag.Value,
				_ => throw new LuaRuntimeException($"{function}: '{name}' must be a boolean."),
			};
		}

		private static int GetOptionInteger(string function, LuaTable options, string name, int fallback)
		{
			var value = options.Get(name);

			return value switch
			{
				LuaNil => fallback,
				LuaNumber number => (int)number.Value,
				_ => throw new LuaRuntimeException($"{function}: '{name}' must be a number."),
			};
		}

		private static string[]? GetOptionStrings(string function, LuaTable options, string name)
		{
			var value = options.Get(name);

			if (value is LuaNil)
				return null;

			if (value is not LuaTable table)
				throw new LuaRuntimeException($"{function}: '{name}' must be a table of strings.");

			var items = new List<string>(table.Length);

			for (var i = 1; i <= table.Length; i++)
			{
				var item = table.Get(i);

				if (item is LuaString text)
					items.Add(text.Value);
				else if (item is not LuaNil)
					throw new LuaRuntimeException($"{function}: '{name}' must be a table of strings.");
			}

			return [.. items];
		}

		// --- Helpers ---

		private static string GetString(string function, LuaValue[] args, int index, string name)
		{
			if (args[index] is not LuaString value)
				throw new LuaRuntimeException($"{function}: argument {index + 1} must be a string ({name}).");

			return value.Value;
		}

		private string GetPath(string function, LuaValue[] args, int index)
		{
			if (args[index] is not LuaString pathVal)
				throw new LuaRuntimeException($"{function}: argument {index + 1} must be a string (path).");
			// Unsafe - ignore the fact that path is outside the working directory.
			return _fileAccess.GetFullPath(pathVal.Value);
		}

		private static void CopyDirectoryRecursive(string source, string dest)
		{
			Directory.CreateDirectory(dest);
			foreach (var file in Directory.GetFiles(source))
			{
				var destFile = Path.Combine(dest, Path.GetFileName(file));
				File.Copy(file, destFile, overwrite: true);
			}
			foreach (var dir in Directory.GetDirectories(source))
			{
				var destDir = Path.Combine(dest, Path.GetFileName(dir));
				CopyDirectoryRecursive(dir, destDir);
			}
		}
	}
}
