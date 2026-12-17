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

		private LuaValue[] Workdir(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return [new LuaValue(_fileAccess.GetWorkingDirectory())];
		}

		private LuaValue[] Read(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.read", "path");
			return [new LuaValue(File.ReadAllText(GetPath(args, 0)))];
		}

		private LuaValue[] ReadLines(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.read_lines", "path");
			var lines = File.ReadAllLines(GetPath(args, 0));
			var result = new LuaTable();
			for (int i = 0; i < lines.Length; i++)
				result[i + 1] = new LuaValue(lines[i]);
			return [result];
		}

		private LuaValue[] ReadBinary(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.read_binary", "path");
			var bytes = File.ReadAllBytes(GetPath(args, 0));
			var result = new LuaTable();
			for (int i = 0; i < bytes.Length; i++)
				result[i + 1] = new LuaValue(bytes[i]);
			return [result];
		}

		private LuaValue[] IsText(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.is_text", "path");
			var path = GetPath(args, 0);
			if (!File.Exists(path))
				return [LuaValue.FromBoolean(false)];
			return [LuaValue.FromBoolean(!FileUtils.IsBinaryFile(path))];
		}

		private LuaValue[] IsBinary(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.is_binary", "path");
			var path = GetPath(args, 0);
			if (!File.Exists(path))
				return [LuaValue.FromBoolean(false)];
			return [LuaValue.FromBoolean(FileUtils.IsBinaryFile(path))];
		}

		private LuaValue[] Write(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.write", "path", "content");
			var path = GetPath(args, 0);
			File.WriteAllText(path, args.Require<string>(1));
			return [LuaValue.Nil];
		}

		private LuaValue[] WriteBinary(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.write_binary", "path", "bytes");
			var path = GetPath(args, 0);
			var bytesTable = args.Require<LuaTable>(1);
			var bytes = new byte[bytesTable.Length];
			for (int i = 0; i < bytesTable.Length; i++)
			{
				if (bytesTable.Get(i + 1).TryRead(out double num))
					bytes[i] = (byte)num;
			}
			File.WriteAllBytes(path, bytes);
			return [LuaValue.Nil];
		}

		private LuaValue[] Append(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.append", "path", "content");
			var path = GetPath(args, 0);
			File.AppendAllText(path, args.Require<string>(1));
			return [LuaValue.Nil];
		}

		private LuaValue[] Exists(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.exists", "path");
			var path = GetPath(args, 0);
			return [LuaValue.FromBoolean((File.Exists(path) || Directory.Exists(path)))];
		}

		private LuaValue[] IsFile(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.is_file", "path");
			return [LuaValue.FromBoolean(File.Exists(GetPath(args, 0)))];
		}

		private LuaValue[] IsDir(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.is_dir", "path");
			return [LuaValue.FromBoolean(Directory.Exists(GetPath(args, 0)))];
		}

		private LuaValue[] List(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.list", "[path]");
			var path = args.Count > 0 && !args[0].IsNil ? GetPath(args, 0) : _fileAccess.GetWorkingDirectory();
			if (!Directory.Exists(path))
				throw args.Error($"directory '{path}' does not exist.");

			var entries = Directory.GetFileSystemEntries(path);
			var result = new LuaTable();
			for (int i = 0; i < entries.Length; i++)
				result[i + 1] = new LuaValue(Path.GetFileName(entries[i]));
			return [result];
		}

		private LuaValue[] Info(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return InfoOrDetail(rawArgs, "fs.info", false);
		}

		private LuaValue[] Detail(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return InfoOrDetail(rawArgs, "fs.detail", true);
		}

		private LuaValue[] InfoOrDetail(LuaValue[] rawArgs, string call, bool detail)
		{
			var args = new LuaApiArgs(rawArgs, call, "path");
			var path = GetPath(args, 0);

			var t = new LuaTable();
			t["name"] = new LuaValue(Path.GetFileName(path));
			t["path"] = new LuaValue(path);
			t["is_file"] = LuaValue.FromBoolean(File.Exists(path));
			t["is_dir"] = LuaValue.FromBoolean(Directory.Exists(path));

			try
			{
				var info = new FileInfo(path);
				FileSystemInfo fsInfo = info;
				if (info.Exists)
				{
					if (detail)
					{
						var fileMetrics = FileUtils.GetFileMetrics(path);
						t["is_binary"] = LuaValue.FromBoolean(fileMetrics.IsBinary);
						t["line_count"] = fileMetrics.LineCount is not null
							? new LuaValue(fileMetrics.LineCount.Value)
							: LuaValue.Nil;
					}
					t["size"] = new LuaValue(info.Length);
				}
				else
				{
					var dirInfo = new DirectoryInfo(path);
					fsInfo = dirInfo;
					if (dirInfo.Exists)
					{
						t["size"] = LuaValue.Nil;
					}
				}
				if (fsInfo.Exists)
				{
					t["created"] = new LuaValue(((DateTimeOffset)fsInfo.CreationTimeUtc).ToUnixTimeSeconds());
					t["modified"] = new LuaValue(((DateTimeOffset)fsInfo.LastWriteTimeUtc).ToUnixTimeSeconds());
					t["accessed"] = new LuaValue(((DateTimeOffset)fsInfo.LastAccessTimeUtc).ToUnixTimeSeconds());
				}
			}
			catch
			{
			}

			return [t];
		}

		private LuaValue[] Size(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.size", "path");
			var path = GetPath(args, 0);
			if (!File.Exists(path))
				return [LuaValue.Nil];
			return [new LuaValue(new FileInfo(path).Length)];
		}

		private LuaValue[] Copy(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.copy", "src", "dest");
			var src = GetPath(args, 0);
			var dest = GetPath(args, 1);

			if (Directory.Exists(src))
				CopyDirectoryRecursive(src, dest);
			else
				File.Copy(src, dest, overwrite: true);

			return [LuaValue.Nil];
		}

		private LuaValue[] Move(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.move", "src", "dest");
			var src = GetPath(args, 0);
			var dest = GetPath(args, 1);

			if (Directory.Exists(src))
				Directory.Move(src, dest);
			else
				File.Move(src, dest, overwrite: true);

			return [LuaValue.Nil];
		}

		private LuaValue[] Delete(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.delete", "path");
			File.Delete(GetPath(args, 0));
			return [LuaValue.Nil];
		}

		private LuaValue[] DeleteDir(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.delete_dir", "path");
			Directory.Delete(GetPath(args, 0), recursive: true);
			return [LuaValue.Nil];
		}

		private LuaValue[] CreateDir(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.create_dir", "path");
			Directory.CreateDirectory(GetPath(args, 0));
			return [LuaValue.Nil];
		}

		private static LuaValue[] Join(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.join", "path");
			if (args.Count < 1)
				throw args.Error("at least 1 argument is expected.");

			var parts = new string[args.Count];
			for (int i = 0; i < args.Count; i++)
				parts[i] = args.Require<string>(i);

			return [new LuaValue(Path.Combine(parts))];
		}

		private static LuaValue[] DirName(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.dirname", "path");
			return [new LuaValue(Path.GetDirectoryName(args.Require<string>(0)) ?? "")];
		}

		private static LuaValue[] BaseName(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.basename", "path");
			return [new LuaValue(Path.GetFileName(args.Require<string>(0)))];
		}

		private static LuaValue[] ExtName(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.extname", "path");
			return [new LuaValue(Path.GetExtension(args.Require<string>(0)))];
		}

		private LuaValue[] Abs(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.abs", "path");
			return [new LuaValue(GetPath(args, 0))];
		}

		private static LuaValue[] ReplaceSeparators(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.replace_separators", "path", "[separator]");
			var path = args.Require<string>(0);
			var separator = args.Optional(1, Path.DirectorySeparatorChar.ToString());

			return [new LuaValue(path.Replace("/", separator).Replace("\\", separator))];
		}

		private LuaValue[] Glob(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.glob", "pattern", "[path]", "[opts]");
			var pattern = args.Require<string>(0);
			var path = args.Optional(1, ".");
			var options = args.OptionalOptions(2);

			var limit = 100;
			var files = true;
			var directories = false;
			var ignore = GlobTextSet.DefaultIgnore;

			if (options is { } opts)
			{
				if (opts.Optional<double>("limit") is { } limitNumber)
					limit = (int)limitNumber;

				if (opts.Optional<bool>("files") is { } filesBoolean)
					files = filesBoolean;

				if (opts.Optional<bool>("directories") is { } directoriesBoolean)
					directories = directoriesBoolean;

				if (opts.Optional<LuaTable>("ignore") is { } ignoreTable)
				{
					var patterns = new List<string>(ignoreTable.Length);

					for (var i = 1; i <= ignoreTable.Length; i++)
					{
						if (!ignoreTable.Get(i).TryRead(out string ignorePattern))
							throw opts.Error("'ignore' must be a table of strings.");

						patterns.Add(ignorePattern);
					}

					ignore = GlobTextSet.ParseNames(patterns, GlobCase.PlatformDefault);
				}
			}

			var start = _fileAccess.GetFullPath(path);

			if (!Directory.Exists(start))
			{
				if (File.Exists(start))
					throw args.Error($"not a directory: {path}");

				throw args.Error($"directory does not exist: {path}");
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
					item["path"] = new LuaValue(entry.FullPath);
					item["relative"] = new LuaValue(
						Path.GetRelativePath(search.StartingPath, entry.FullPath));
					item["name"] = new LuaValue(entry.Name);
					item["is_dir"] = LuaValue.FromBoolean(entry.IsDirectory);

					result[index++] = item;
				}

				return [result];
			}
			catch (GlobException exception)
			{
				throw new LuaRuntimeException(exception.Message);
			}
		}

		private LuaValue[] Grep(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "fs.grep", "pattern", "[path]", "[opts]");
			const string function = "fs.grep";

			var pattern = args.Require<string>(0);
			var path = args.Optional(1, ".");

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

			if (args.OptionalOptions(2) is { } options)
			{
				include = options.Optional("include", include);
				exclude = GetOptionStrings(options, "exclude");
				ignore = GetOptionStrings(options, "ignore");
				ignoreCase = options.Optional("ignore_case", ignoreCase);
				fixedStrings = options.Optional("fixed", fixedStrings);
				wholeWord = options.Optional("whole_word", wholeWord);
				onlyMatching = options.Optional("only_matching", onlyMatching);
				beforeContext = GetOptionInteger(options, "before_context", beforeContext);
				afterContext = GetOptionInteger(options, "after_context", afterContext);
				maxLineLength = GetOptionInteger(options, "max_line_length", maxLineLength);
				maxFileSize = GetOptionInteger(options, "max_file_size", maxFileSize);
				limitFiles = GetOptionInteger(options, "limit_files", limitFiles);
				limitLinesPerFile = GetOptionInteger(options, "limit_lines_per_file", limitLinesPerFile);
				timeout = GetOptionInteger(options, "timeout", timeout);
			}

			try
			{
				var grepOptions = new GrepOptions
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
					? GrepSearch.SearchFile(fullPath, workingDirectory, grepOptions, cancellationToken: token)
					: GrepSearch.Search(
						GlobSearch.From(include, fullPath, GlobPathMatcher.DefaultOptions),
						grepOptions, workingDirectory, cancellationToken: token);

				return [BuildGrepFiles(result), BuildGrepStats(result)];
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
					entry["line"] = new LuaValue(line.Number);
					entry["text"] = new LuaValue(line.Text);
					entry["is_context"] = LuaValue.FromBoolean(line.IsContext);
					entry["is_truncated"] = LuaValue.FromBoolean(line.IsTruncated);

					if (!line.IsContext)
					{
						if (line.Column is { } column)
							entry["column"] = new LuaValue(column);

						if (line.Match is { } match)
							entry["match"] = new LuaValue(match);
					}

					lines[lineIndex++] = entry;
				}

				var fileTable = new LuaTable();
				fileTable["path"] = new LuaValue(file.FullPath);
				fileTable["relative"] = new LuaValue(file.RelativePath);
				fileTable["matches"] = new LuaValue(file.MatchCount);
				fileTable["truncated"] = LuaValue.FromBoolean(file.Truncated);
				fileTable["lines"] = lines;

				files[fileIndex++] = fileTable;
			}

			return files;
		}

		private static LuaTable BuildGrepStats(GrepResult result)
		{
			var stats = new LuaTable();
			stats["files"] = new LuaValue(result.Files.Count);
			stats["scanned_files"] = new LuaValue(result.ScannedFiles);
			stats["matches"] = new LuaValue(result.MatchCount);
			stats["context_lines"] = new LuaValue(result.ContextLineCount);
			stats["truncated"] = LuaValue.FromBoolean(result.Truncated);
			stats["skipped_binary"] = new LuaValue(result.SkippedBinaryFiles);
			stats["skipped_large"] = new LuaValue(result.SkippedLargeFiles);
			stats["skipped_unreadable"] = new LuaValue(result.UnreadableFiles);
			return stats;
		}

		private static int GetOptionInteger(LuaApiOptions options, string name, int fallback)
		{
			var number = options.Optional<double>(name);
			return number is null ? fallback : (int)number.Value;
		}

		private static string[]? GetOptionStrings(LuaApiOptions options, string name)
		{
			if (options.Optional<LuaTable>(name) is not { } table)
				return null;

			var items = new List<string>(table.Length);

			for (var i = 1; i <= table.Length; i++)
			{
				if (!table.Get(i).TryRead(out string text))
					throw options.Error($"'{name}' must be a table of strings.");

				items.Add(text);
			}

			return [.. items];
		}

		// --- Helpers ---

		private string GetPath(LuaApiArgs args, int index)
		{
			// Unsafe - ignore the fact that path is outside the working directory.
			return _fileAccess.GetFullPath(args.Require<string>(index));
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
