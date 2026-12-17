using System.Numerics;
using AsyncLua;
using AsyncLua.Values;
using LLMDesktopAssistant.Calculation;
using LLMDesktopAssistant.Calculation.Ast;
using LLMDesktopAssistant.Localization;

namespace LLMDesktopAssistant.Scripting.Lua.API
{
	/// <summary>
	/// Lua API extending the built-in math library: <c>math.*</c>.
	/// Adds expression evaluation, variable binding, complex numbers,
	/// numerical integration, differentiation, and equation solving.
	/// </summary>
	[LuaApi(chatScoped: false)]
	public class LuaApiMath : LuaApiBase
	{
		/// <inheritdoc/>
		public override string Name => "math";

		/// <inheritdoc/>
		public override string Description => "Mathematics beyond the built-in library: expression parsing and evaluation, equation solving, numerical integration and differentiation, complex numbers and constants.";

		/// <inheritdoc/>
		public override LocaleKeyBase NameKey => Locale.GetKey("lua.api.math");

		/// <inheritdoc/>
		public override LocaleKeyBase DescriptionKey => Locale.GetKey("lua.api.math.description");

		/// <inheritdoc/>
		public override string? Namespace => "math";

		/// <inheritdoc/>
		public override string? Manuals => """
			--- math - extended mathematics API

			Supplements the built-in Lua math library with expression parsing/evaluation,
			complex numbers, numerical integration/differentiation, and equation solving.

			NEW FUNCTIONS:

			--- math.parse(expression)
			  Parses a mathematical expression string into a callable function.
			  The returned function accepts an optional table of variable values.
			  This is more efficient than math.evaluate for repeated evaluation.
			  Parameters:
			    - expression: string - expression to parse (e.g. "x^2 + 2*x + 1")
			  Returns: function(vars) -> number|table
			  Example:
			    local f = math.parse("x^2 + 2*x + 1")
			    f({x = 0})  → 1
			    f({x = 1})  → 4
			    f({x = 2})  → 9

			--- math.evaluate(expression, [vars])
			  Evaluates a mathematical expression string with optional variable bindings.
			  Supports complex numbers, integrals, derivatives, all math functions.
			  Parameters:
			    - expression: string - expression to evaluate
			    - vars: table (optional) - variable bindings {x = 3, y = 5}
			  Returns: number (real) or table {real, imag} for complex results
			  Examples:
			    math.evaluate("sin(pi/4)^2 + cos(pi/4)^2")     → 1.0
			    math.evaluate("2*x + y", {x = 3, y = 5})       → 11.0
			    math.evaluate("(3+4i) * (2-5i")                → {real=26, imag=-7}
			    math.evaluate("integral(x^2, x, 0, 10)")       → 333.333...

			--- math.solve(equation, [variable], [rangeStart], [rangeEnd], [scanStep])
			  Solves f(x) = 0 numerically using the bisection method.
			  Parameters:
			    - equation: string - equation to solve (e.g. "x^2 - 5*x + 6 = 0")
			    - variable: string (optional, default "x")
			    - rangeStart: number (optional, default -100)
			    - rangeEnd: number (optional, default 100)
			    - scanStep: number (optional, default 0.1)
			  Returns: table - array of found roots (may be empty)
			  Examples:
			    math.solve("x^2 - 5*x + 6 = 0")  → {2.0, 3.0}
			    math.solve("cos(x) - x", "x", 0, 10, 0.01)  → {~0.739}

			--- math.integral(f, a, b, [steps])
			  Numerically integrates a Lua function over [a, b].
			  Parameters:
			    - f: function(x) - function to integrate
			    - a: number - lower bound
			    - b: number - upper bound
			    - steps: number (optional, default 1000) - Simpson steps
			  Returns: number
			  Example:
			    math.integral(function(x) return x^2 end, 0, 10)  → 333.333...

			--- math.derivative(f, x)
			  Numerically differentiates a Lua function at point x.
			  Parameters:
			    - f: function(x) - function to differentiate
			    - x: number - point to evaluate at
			  Returns: number
			  Example:
			    math.derivative(function(x) return x^3 end, 5)  → ~75.0

			--- math.complex(real, imag)
			  Creates a complex number as a table {real, imag}.
			--- math.mag(z)
			  Magnitude of a complex number (or absolute value of a real).
			--- math.conj(z)
			  Conjugate of a complex number.
			--- math.real(z)
			  Real part of a complex number (or the number itself).
			--- math.imag(z)
			  Imaginary part of a complex number.

			--- math.log2(x)       - logarithm base 2
			--- math.logb(x, base) - logarithm with arbitrary base
			--- math.cbrt(x)       - cube root
			--- math.gamma(x)      - Gamma function (Lanczos approximation)
			--- math.factorial(n)  - factorial
			--- math.round(x)      - round to nearest integer
			--- math.trunc(x)      - truncate toward zero
			--- math.sind(x)       - sine (x in degrees)
			--- math.cosd(x)       - cosine (x in degrees)
			--- math.tand(x)       - tangent (x in degrees)

			CONSTANTS (via math.constants):

			--- math.constants.pi      - π = 3.141592653589793
			--- math.constants.e       - e = 2.718281828459045
			--- math.constants.phi     - φ = 1.618033988749895 (golden ratio)
			--- math.constants.tau     - τ = 6.283185307179586
			--- math.constants.gamma   - γ = 0.5772156649015328 (Euler-Mascheroni)
			--- math.constants.g       - g = 9.81 (Earth's gravitational acceleration)
			--- math.constants.c       - c = 299792458 (speed of light)
			--- math.constants.halfpi  - π/2 = 1.5707963267948966
			--- math.constants.sqrt2   - √2 = 1.4142135623730951
			--- math.constants.sqrt3   - √3 = 1.7320508075688772
			--- math.constants.ln2     - ln(2) = 0.6931471805599453

			EXAMPLES:

			  -- Parse once, evaluate many times
			  local f = math.parse("x^2 + 2*x + 1")
			  for i = 0, 5 do
			    print(f({x = i}))
			  end  → 1, 4, 9, 16, 25, 36

			  -- Evaluate with variables
			  math.evaluate("a * b + c", {a = 2, b = 3, c = 1})  → 7

			  -- Complex arithmetic
			  local z = math.evaluate("(1+2i) / (3+4i)")
			  print(z.real, z.imag)  → 0.44, 0.08

			  -- Solve equations
			  local roots = math.solve("x^3 - 6*x^2 + 11*x - 6 = 0")
			  for _, r in ipairs(roots) do print(r) end  → 1, 2, 3

			  -- Numerical methods with Lua functions
			  local area = math.integral(function(x) return math.sin(x) end, 0, math.pi)
			  print(area)  → ~2.0

			  local slope = math.derivative(function(x) return x^3 end, 5)
			  print(slope)  → ~75.0

			  -- Constants
			  print(math.constants.phi)   → 1.61803...
			  print(math.constants.sqrt2) → 1.41421...
			""";

		public override LuaScriptCleanup? Populate(LuaTable globals, LuaTable ns, LuaService luaService)
		{
			// Core
			ns["parse"] = new LuaCallbackFunction(Parse);
			ns["evaluate"] = new LuaCallbackFunction(Evaluate);
			ns["solve"] = new LuaCallbackFunction(Solve);

			// Numerical methods
			ns["integral"] = new LuaCallbackFunction(Integral);
			ns["derivative"] = new LuaCallbackFunction(Derivative);

			// Complex number support
			ns["complex"] = new LuaCallbackFunction(MakeComplex);
			ns["mag"] = new LuaCallbackFunction(Mag);
			ns["conj"] = new LuaCallbackFunction(Conj);
			ns["real"] = new LuaCallbackFunction(Real);
			ns["imag"] = new LuaCallbackFunction(Imag);

			// Extra math functions
			ns["log2"] = new LuaCallbackFunction(Log2);
			ns["logb"] = new LuaCallbackFunction(LogB);
			ns["cbrt"] = new LuaCallbackFunction(Cbrt);
			ns["gamma"] = new LuaCallbackFunction(Gamma);
			ns["factorial"] = new LuaCallbackFunction(Factorial);
			ns["round"] = new LuaCallbackFunction(Round);
			ns["trunc"] = new LuaCallbackFunction(Trunc);
			ns["sind"] = new LuaCallbackFunction(Sind);
			ns["cosd"] = new LuaCallbackFunction(Cosd);
			ns["tand"] = new LuaCallbackFunction(Tand);

			// Constants table
			var constants = new LuaTable();
			constants["pi"] = new LuaValue(Math.PI);
			constants["e"] = new LuaValue(double.E);
			constants["phi"] = new LuaValue(1.618033988749895);
			constants["tau"] = new LuaValue(6.283185307179586);
			constants["gamma"] = new LuaValue(0.5772156649015328);
			constants["g"] = new LuaValue(9.81);
			constants["c"] = new LuaValue(299792458.0);
			constants["inf"] = new LuaValue(double.PositiveInfinity);
			constants["nan"] = new LuaValue(double.NaN);
			constants["halfpi"] = new LuaValue(Math.PI / 2);
			constants["sqrt2"] = new LuaValue(1.4142135623730951);
			constants["sqrt3"] = new LuaValue(1.7320508075688772);
			constants["ln2"] = new LuaValue(0.6931471805599453);
			ns["constants"] = constants;

			return null;
		}

		// ============================================================
		//  math.parse(expression) → function(vars)
		// ============================================================

		private LuaValue[] Parse(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.parse", "expression");
			var expression = args.Require<string>(0);

			MathEntity parsed;
			try
			{
				parsed = MathExpressionParser.Parse(expression);
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"math.parse() error: {ex.Message}");
			}

			var capturedEntity = parsed;

			var closure = new LuaCallbackFunction((c, a) =>
			{
				var evalCtx = new MathEvaluationContext();
				var hasVars = a.Length >= 1 && a[0].Type == LuaType.Table;
				if (hasVars)
					evalCtx.PushScope(ReadVariables(a[0].AsTableUnsafe()));

				try
				{
					var result = capturedEntity.Evaluate(evalCtx);
					var complex = result.ToComplexOrThrow();

					if (complex.Imaginary == 0)
						return [new LuaValue(complex.Real)];

					var tbl = new LuaTable();
					tbl["real"] = new LuaValue(complex.Real);
					tbl["imag"] = new LuaValue(complex.Imaginary);
					return [tbl];
				}
				catch (Exception ex)
				{
					throw new LuaRuntimeException($"math.parse() evaluation error: {ex.Message}");
				}
				finally
				{
					if (hasVars)
						evalCtx.PopScope();
				}
			});

			return [closure];
		}

		// ============================================================
		//  math.evaluate(expression, [vars])
		// ============================================================

		private LuaValue[] Evaluate(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.evaluate", "expression", "[vars]");
			var expression = args.Require<string>(0);
			var vars = args.Optional<LuaTable>(1);

			try
			{
				var parsed = MathExpressionParser.Parse(expression);
				var evalCtx = new MathEvaluationContext();

				if (vars is not null)
					evalCtx.PushScope(ReadVariables(vars));

				MathEntity result;
				try
				{
					result = parsed.Evaluate(evalCtx);
				}
				finally
				{
					if (vars is not null)
						evalCtx.PopScope();
				}

				var complexNumber = result.ToComplexOrThrow();

				if (complexNumber.Imaginary == 0)
					return [new LuaValue(complexNumber.Real)];

				var tbl = new LuaTable();
				tbl["real"] = new LuaValue(complexNumber.Real);
				tbl["imag"] = new LuaValue(complexNumber.Imaginary);
				return [tbl];
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"math.evaluate() error: {ex.Message}");
			}
		}

		// ============================================================
		//  math.solve(equation, [variable], [rangeStart], [rangeEnd], [scanStep])
		// ============================================================

		private LuaValue[] Solve(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.solve", "equation", "[variable]", "[rangeStart]", "[rangeEnd]", "[scanStep]");
			var equation = args.Require<string>(0);

			var variable = args.Optional(1, "x");
			var rangeStart = args.Optional(2, -100.0);
			var rangeEnd = args.Optional(3, 100.0);
			var scanStep = args.Optional(4, 0.1);

			try
			{
				string expressionStr = equation;
				if (expressionStr.Contains('='))
				{
					var parts = expressionStr.Split('=', 2);
					expressionStr = $"({parts[0].Trim()}) - ({parts[1].Trim()})";
				}

				var parsed = MathExpressionParser.Parse(expressionStr);
				var roots = MathEquationSolver.FindRoots(parsed, variable, rangeStart, rangeEnd, scanStep);

				var resultTable = new LuaTable();
				for (int i = 0; i < roots.Length; i++)
					resultTable[i + 1] = new LuaValue(roots[i]);

				return [resultTable];
			}
			catch (Exception ex)
			{
				throw new LuaRuntimeException($"math.solve() error: {ex.Message}");
			}
		}

		// ============================================================
		//  math.integral(f, a, b, [steps])
		// ============================================================

		private LuaValue[] Integral(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.integral", "f", "a", "b", "[steps]");
			if (args[0].Type != LuaType.Function)
				throw args.Error("argument 1 (f) must be a function.");

			var func = args[0].AsFunctionUnsafe();
			double a = args.Require<double>(1);
			double b = args.Require<double>(2);
			int steps = (int)args.Optional(3, (double)NumericalIntegration.DefaultSteps);

			double h = (b - a) / steps;
			double sum = 0;

			for (int i = 0; i < steps; i++)
			{
				double x0 = a + i * h;
				double x1 = x0 + h;
				double xm = (x0 + x1) / 2;

				double f0 = CallFunction(func, ctx, x0);
				double fm = CallFunction(func, ctx, xm);
				double f1 = CallFunction(func, ctx, x1);

				sum += h / 6 * (f0 + 4 * fm + f1);
			}

			return [new LuaValue(sum)];
		}

		// ============================================================
		//  math.derivative(f, x)
		// ============================================================

		private LuaValue[] Derivative(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.derivative", "f", "x");
			if (args[0].Type != LuaType.Function)
				throw args.Error("argument 1 (f) must be a function.");

			var func = args[0].AsFunctionUnsafe();
			double x = args.Require<double>(1);
			const double h = NumericalDifferentiation.DefaultStepSize;
			double fp = CallFunction(func, ctx, x + h);
			double fm = CallFunction(func, ctx, x - h);

			return [new LuaValue((fp - fm) / (2 * h))];
		}

		// ============================================================
		//  Complex number utilities
		// ============================================================

		private LuaValue[] MakeComplex(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.complex", "real", "imag");
			double real = args.Require<double>(0);
			double imag = args.Require<double>(1);

			var tbl = new LuaTable();
			tbl["real"] = new LuaValue(real);
			tbl["imag"] = new LuaValue(imag);
			return [tbl];
		}

		private LuaValue[] Mag(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.mag", "z");
			var (re, im) = GetComplex(args);
			return [new LuaValue(Math.Sqrt(re * re + im * im))];
		}

		private LuaValue[] Conj(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.conj", "z");
			var (re, im) = GetComplex(args);
			var tbl = new LuaTable();
			tbl["real"] = new LuaValue(re);
			tbl["imag"] = new LuaValue(-im);
			return [tbl];
		}

		private LuaValue[] Real(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.real", "z");
			var (re, _) = GetComplex(args);
			return [new LuaValue(re)];
		}

		private LuaValue[] Imag(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.imag", "z");
			var (_, im) = GetComplex(args);
			return [new LuaValue(im)];
		}

		// ============================================================
		//  Extra math functions
		// ============================================================

		private LuaValue[] Log2(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.log2", "x");
			return [new LuaValue(Math.Log(args.Require<double>(0), 2))];
		}

		private LuaValue[] LogB(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.logb", "x", "base");
			double x = args.Require<double>(0);
			double b = args.Require<double>(1);
			return [new LuaValue(Math.Log(x, b))];
		}

		private LuaValue[] Cbrt(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.cbrt", "x");
			return [new LuaValue(Math.Cbrt(args.Require<double>(0)))];
		}

		private LuaValue[] Gamma(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.gamma", "z");
			var (re, im) = GetComplex(args);
			return [new LuaValue(SpecialFunctions.Gamma(new Complex(re, im)).Real)];
		}

		private LuaValue[] Factorial(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.factorial", "z");
			var (re, im) = GetComplex(args);
			return [new LuaValue(SpecialFunctions.Factorial(new Complex(re, im)).Real)];
		}

		private LuaValue[] Round(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.round", "x");
			return [new LuaValue(Math.Round(args.Require<double>(0)))];
		}

		private LuaValue[] Trunc(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.trunc", "x");
			return [new LuaValue(Math.Truncate(args.Require<double>(0)))];
		}

		private LuaValue[] Sind(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.sind", "x");
			return [new LuaValue(Math.Sin(args.Require<double>(0) * Math.PI / 180.0))];
		}

		private LuaValue[] Cosd(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.cosd", "x");
			return [new LuaValue(Math.Cos(args.Require<double>(0) * Math.PI / 180.0))];
		}

		private LuaValue[] Tand(LuaCallingContext ctx, LuaValue[] rawArgs)
		{
			var args = new LuaApiArgs(rawArgs, "math.tand", "x");
			return [new LuaValue(Math.Tan(args.Require<double>(0) * Math.PI / 180.0))];
		}

		// ============================================================
		//  Helpers
		// ============================================================

		private static Dictionary<string, MathEntity> ReadVariables(LuaTable vars)
		{
			var scope = new Dictionary<string, MathEntity>();
			foreach (var key in vars.Keys)
			{
				if (key.Type != LuaType.String)
					continue;

				var name = key.AsStringUnsafe();
				var val = vars.Get(key);
				if (val.Type == LuaType.Number)
				{
					scope[name] = new ConstantEntity(new Complex(val.AsNumberUnsafe(), 0));
					continue;
				}

				if (val.Type == LuaType.Table)
				{
					var t = val.AsTableUnsafe();
					double re = t.Get("real").TryRead(out double reNum) ? reNum : 0;
					double im = t.Get("imag").TryRead(out double imNum) ? imNum : 0;
					scope[name] = new ConstantEntity(new Complex(re, im));
				}
			}

			return scope;
		}

		private static (double real, double imag) GetComplex(LuaApiArgs args)
		{
			var value = args[0];
			if (value.Type == LuaType.Table)
			{
				var tbl = value.AsTableUnsafe();
				double real = tbl.Get("real").TryRead(out double reNum) ? reNum : 0;
				double imag = tbl.Get("imag").TryRead(out double imNum) ? imNum : 0;
				return (real, imag);
			}

			if (value.Type == LuaType.Number)
				return (value.AsNumberUnsafe(), 0);

			throw args.Error("argument 1 (z) must be a number or a complex table.");
		}

		private static double CallFunction(LuaFunction func, LuaCallingContext ctx, double x)
		{
			var result = func.Invoke(ctx, new LuaValue(x));
			if (result.Length > 0 && result[0].Type == LuaType.Number)
				return result[0].AsNumberUnsafe();
			throw new LuaRuntimeException("Function returned non-numeric value.");
		}
	}
}
