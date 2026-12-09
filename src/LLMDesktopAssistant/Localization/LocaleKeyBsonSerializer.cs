using System.Collections.Immutable;
using LiteDB;

namespace LLMDesktopAssistant.Localization
{
	/// <summary>
	/// Registers the LiteDB/BSON representation of <see cref="LocaleKeyBase"/>: a discriminated object so a
	/// persisted key survives a restart - <c>{ "type": "default" | "const" | "formatted" | "table", "key": "…",
	/// "args": […], "entries": { "…": "…" } }</c> (<c>args</c> only for <see cref="LocaleFormattedKey"/>, <c>entries</c>
	/// only for <see cref="LocaleTableKey"/>, which spells the invariant locale <c>iv</c> instead of an empty field
	/// name). Kept in lock-step with the JSON representation in <c>JsonLocaleKeyConverter</c>.
	/// </summary>
	public static class LocaleKeyBsonSerializer
	{
		/// <summary>Registers the serializer on the given mapper.</summary>
		public static void Register(BsonMapper mapper)
		{
			mapper.RegisterType<LocaleKeyBase>(key =>
			{
				var doc = new BsonDocument();
				switch (key)
				{
					case LocaleConstKey:
						doc["type"] = "const";
						break;
					case LocaleFormattedKey formatted:
						doc["type"] = "formatted";
						doc["args"] = new BsonArray(formatted.FormatArgs.Select(arg =>
							arg is null ? BsonValue.Null : new BsonValue(arg)));
						break;
					case LocaleTableKey table:
						doc["type"] = "table";
						doc["entries"] = ToBsonEntries(table.Entries);
						break;
					case LocaleKey:
					default:
						doc["type"] = "default";
						break;
				}
				doc["key"] = key.Key;
				return doc;
			}, bson =>
			{
				if (bson.IsNull)
					return null!;
				var doc = bson.AsDocument;
				var type = doc["type"].AsString;

				// A table derives its key from the map, so it does not read the stored 'key' at all.
				if (type == "table")
					return new LocaleTableKey(ReadEntries(doc));

				var key = doc["key"].AsString;
				switch (type)
				{
					case "const":
						return new LocaleConstKey(key);
					case "formatted":
						var args = doc["args"].AsArray
							.Select(arg => arg.IsNull ? null : arg.AsString)
							.ToImmutableArray();
						return new LocaleFormattedKey(key, args);
					default:
						return LocaleKey.GetOrCreate(key);
				}
			});
		}

		private static BsonDocument ToBsonEntries(IReadOnlyDictionary<string, string> entries)
		{
			var document = new BsonDocument();
			foreach (var (code, text) in entries)
				document[code.Length == 0 ? LanguageCodes.Invariant : code] = text;

			return document;
		}

		private static Dictionary<string, string> ReadEntries(BsonDocument document)
		{
			var entries = document["entries"].AsDocument;
			return entries.Keys.ToDictionary(
				code => code,
				code => entries[code].AsString,
				StringComparer.OrdinalIgnoreCase);
		}
	}
}
