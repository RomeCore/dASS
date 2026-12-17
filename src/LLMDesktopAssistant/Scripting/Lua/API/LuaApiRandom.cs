using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Localization;
using LLMDesktopAssistant.Utils.Dice;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API for random number generation and sampling: <c>random.*</c>.
	/// Registered in the global namespace as "random".
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiRandom : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "random";

		/// <inheritdoc/>
		public override string Description => "Random values and sampling: numbers, integers, booleans, choices, shuffles, GUIDs, bytes, dice notation rolls and seeding.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.random");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.random.description");

		/// <inheritdoc/>
		public override string? Namespace => "random";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- random - random number generation and sampling API

			Provides various randomisation functions.

			FUNCTIONS:

			--- random.number([min], max)
			  Returns a random floating-point number.
			  If called with one argument: returns [0, max].
			  If called with two arguments: returns [min, max].
			  Parameters:
			    - min: number (optional) - lower bound (inclusive), default 0
			    - max: number - upper bound (inclusive)
			  Returns: number

			--- random.integer([min], max)
			  Returns a random integer.
			  If called with one argument: returns [1, max].
			  If called with two arguments: returns [min, max] (both inclusive).
			  Parameters:
			    - min: number (optional) - lower bound (inclusive), default 1
			    - max: number - upper bound (inclusive)
			  Returns: integer

			--- random.boolean([chance])
			  Returns true or false with the given probability.
			  Parameters:
			    - chance: number (optional, default 0.5) - probability of true, 0 to 1
			  Returns: boolean

			--- random.choice(array, [n])
			  Returns random element(s) from an array table.
			  If n is nil or 1: returns a single random element.
			  If n > 1: returns an array of n unique random elements.
			  Parameters:
			    - array: table - array to pick from (1-based, non-sparse)
			    - n: number (optional) - number of elements to pick
			  Returns: element or array of elements
			  Throws if n > #array.

			--- random.shuffle(array)
			  Shuffles the array in-place using Fisher-Yates algorithm.
			  Parameters:
			    - array: table - array to shuffle (1-based)
			  Returns: the same table (mutated)

			--- random.guid()
			  Generates a random GUID/UUID string.
			  Returns: string - e.g. "550e8400-e29b-41d4-a716-446655440000"

			--- random.bytes(n)
			  Returns an array of n random bytes (0-255).
			  Parameters:
			    - n: number - number of bytes to generate
			  Returns: table - array of integers

			--- random.dice(expression, [repeat])
			  Rolls dice written in standard dice notation.
			  Notation:
				- XdY or dY: X dice with Y faces (d20, 2d6); d% is a d100
				- +N / -N: flat modifiers, several groups allowed (1d20+5, 1d8+2d6+3)
				- khN / klN: keep the N highest / lowest dice (4d6kh3, 2d20kh1)
				- dhN / dlN: drop the N highest / lowest dice (4d6dl1)
				- ! or !N: exploding dice, on the maximum face or on N and above (3d6!, 2d10!9)
				- rN / rrN: reroll dice showing N once / until they differ (4d6r1, 4d6rr1)
			  Parameters:
				- expression: string - the dice expression
				- repeat: number (optional, default 1) - how many times to roll it
			  Returns: table { expression, total, text, dice } for a single roll,
			  an array of such tables when repeat > 1 (same rule as random.choice).
			  'dice' holds the kept faces. Throws on an invalid expression.

			--- random.seed([seed])
			  Seeds the random number generator.
			  If called without arguments, seeds with Guid.NewGuid().
			  Parameters:
				- seed: number (optional) - explicit seed value
			  Returns: nil

			EXAMPLES:

			  -- Dice roll
			  local roll = random.integer(1, 6)

			  -- Random float
			  local pct = random.number(0, 1)

			  -- 30% chance
			  if random.boolean(0.3) then print("lucky!") end

			  -- Pick one
			  local pick = random.choice({"rock", "paper", "scissors"})

			  -- Pick many
			  local picks = random.choice({"a","b","c","d","e"}, 3)

			  -- Shuffle
			  local deck = {1,2,3,4,5,6}
			  random.shuffle(deck)

			  -- GUID
			  print(random.guid())

			  -- Dice
			  local roll = random.dice("2d20kh1+5")
			  print(roll.total, roll.text)

			  -- Several rolls of the same expression
			  local rolls = random.dice("1d20", 3)
			  print(rolls[1].total, rolls[3].total)
			""";

		private Random _rng = new();

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			ns["number"] = new LuaCallbackFunction(Number);
			ns["integer"] = new LuaCallbackFunction(Integer);
			ns["boolean"] = new LuaCallbackFunction(Boolean);
			ns["choice"] = new LuaCallbackFunction(Choice);
			ns["shuffle"] = new LuaCallbackFunction(Shuffle);
			ns["guid"] = new LuaCallbackFunction(Guid);
			ns["bytes"] = new LuaCallbackFunction(Bytes);
			ns["dice"] = new LuaCallbackFunction(Dice);
			ns["seed"] = new LuaCallbackFunction(Seed);
			return null;
		}

		private LuaValue[] Number(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.number", "[min]", "max");

			if (args.Count == 1)
			{
				var max = args.Require<double>(0);
				return [new LuaValue(_rng.NextDouble() * max)];
			}

			var min = args.Require<double>(0);
			var max2 = args.Require<double>(1);
			return [new LuaValue(min + _rng.NextDouble() * (max2 - min))];
		}

		private LuaValue[] Integer(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.integer", "[min]", "max");

			if (args.Count == 1)
			{
				var max = args.Require<int>(0);
				return [new LuaValue(_rng.Next(1, max + 1))];
			}

			var min = args.Require<int>(0);
			var max2 = args.Require<int>(1);
			return [new LuaValue(_rng.Next(min, max2 + 1))];
		}

		private LuaValue[] Boolean(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.boolean", "[chance]");

			double chance = args.Optional(0, 0.5);
			if (chance < 0 || chance > 1)
				throw args.Error("argument 1 (chance) must be between 0 and 1.");

			return [LuaValue.FromBoolean(_rng.NextDouble() < chance)];
		}

		private LuaValue[] Choice(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.choice", "array", "[n]");
			var array = args.Require<LuaTable>(0);

			var length = array.Length;
			if (length == 0)
				throw args.Error("the array is empty.");

			// If n is nil, return a single element
			if (args.Optional<double>(1) is not { } nValue)
			{
				return [array.Get(_rng.Next(1, length + 1))];
			}

			int n = (int)nValue;

			if (n < 1)
				throw args.Error("argument 2 (n) must be at least 1.");
			if (n > length)
				throw args.Error($"argument 2 (n) ({n}) exceeds array length ({length}).");

			// Fisher-Yates partial shuffle - pick first n elements
			var result = new LuaTable();

			// Copy indices
			var indices = new int[length];
			for (int i = 0; i < length; i++)
				indices[i] = i + 1;

			// Partial Fisher-Yates
			for (int i = 0; i < n; i++)
			{
				int j = _rng.Next(i, length);
				// swap
				int temp = indices[i];
				indices[i] = indices[j];
				indices[j] = temp;

				result[i + 1] = array.Get(indices[i]);
			}

			return [result];
		}

		private LuaValue[] Shuffle(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.shuffle", "array");
			var t = args.Require<LuaTable>(0);

			int len = t.Length;
			if (len <= 1)
				return [t];

			// Fisher-Yates in-place
			for (int i = len; i >= 2; i--)
			{
				int j = _rng.Next(1, i + 1);
				// swap t[i] and t[j]
				var tmp = t.Get(i);
				t.Set(i, t.Get(j));
				t.Set(j, tmp);
			}

			return [t];
		}

		private static LuaValue[] Guid(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			return [new LuaValue(System.Guid.NewGuid().ToString())];
		}

		private LuaValue[] Bytes(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.bytes", "n");
			int n = args.Require<int>(0);
			if (n < 0)
				throw args.Error("argument 1 (n) must be non-negative.");

			var buffer = new byte[n];
			_rng.NextBytes(buffer);

			var result = new LuaTable();
			for (int i = 0; i < n; i++)
				result[i + 1] = new LuaValue(buffer[i]);

			return [result];
		}

		private LuaValue[] Dice(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.dice", "expression", "[repeat]");
			var expressionText = args.Require<string>(0);

			var repeat = args.Optional<double>(1) is { } repeatValue ? (int)repeatValue : 1;
			if (repeat < 1 || repeat > DiceLimits.MaxRepeat)
			{
				throw args.Error($"argument 2 (repeat) must be between 1 and {DiceLimits.MaxRepeat}.");
			}

			DiceExpression expression;
			try
			{
				expression = DiceExpressionParser.Parse(expressionText);
			}
			catch (DiceExpressionException exception)
			{
				throw new LuaRuntimeException(exception.Message);
			}

			var roller = new DiceRoller(_rng);

			if (repeat == 1)
				return [ToLuaTable(roller.Roll(expression))];

			var rolls = new LuaTable();
			for (var index = 0; index < repeat; index++)
				rolls[index + 1] = ToLuaTable(roller.Roll(expression));

			return [rolls];
		}

		private static LuaTable ToLuaTable(DiceRollResult roll)
		{
			var dice = new LuaTable();
			var index = 0;

			foreach (var value in roll.KeptValues)
				dice[++index] = new LuaValue(value);

			var table = new LuaTable();
			table["expression"] = new LuaValue(roll.Expression.ToNotation());
			table["total"] = new LuaValue(roll.Total);
			table["text"] = new LuaValue(roll.ToText());
			table["dice"] = dice;
			return table;
		}

		private LuaValue[] Seed(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "random.seed", "[seed]");

			if (args.Count == 0 || args[0].IsNil)
			{
				_rng = new();
				return [LuaValue.Nil];
			}

			_rng = new Random(args.Require<int>(0));
			return [LuaValue.Nil];
		}
	}
}
