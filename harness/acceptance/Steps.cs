// Step definitions: static methods marked [Given], [When] or [Then] with a Cucumber expression
// (https://github.com/cucumber/cucumber-expressions): {int}, {float}, {word}, {string} ("quoted" or 'quoted'),
// {building} (a building's name as the game shows it), optional text in parentheses ("cycle(s)") and alternatives
// with a slash ("is/are"). An expression that starts with ^ and ends with $ is a regular expression.
//
// A step method returns void or IEnumerator (to let frames or game time pass) and fails by throwing: Expect.That
// for a check, anything else counts as an error in the step. Parameters follow the expression's order; a last
// parameter of type DataTable or DocString receives the step's table or doc string.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace OniTests.Acceptance
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public abstract class StepAttribute : Attribute
    {
        protected StepAttribute(string expression, StepKind kind)
        {
            Expression = expression;
            Kind = kind;
        }

        public string Expression { get; }
        public StepKind Kind { get; }
    }

    public sealed class GivenAttribute : StepAttribute { public GivenAttribute(string expression) : base(expression, StepKind.Given) { } }
    public sealed class WhenAttribute : StepAttribute { public WhenAttribute(string expression) : base(expression, StepKind.When) { } }
    public sealed class ThenAttribute : StepAttribute { public ThenAttribute(string expression) : base(expression, StepKind.Then) { } }

    public sealed class DataTable
    {
        public DataTable(List<string[]> rows) { Rows = rows ?? new List<string[]>(); }
        public List<string[]> Rows { get; }
        /// <summary>The rows after the first, as header name to cell.</summary>
        public List<Dictionary<string, string>> Records() =>
            Rows.Skip(1).Select(r => Rows[0].Select((h, i) => new KeyValuePair<string, string>(h, i < r.Length ? r[i] : ""))
                .ToDictionary(p => p.Key, p => p.Value)).ToList();
    }

    public sealed class DocString
    {
        public DocString(string text) { Text = text ?? ""; }
        public string Text { get; }
    }

    /// <summary>A check that did not hold: the step fails with this message.</summary>
    public sealed class StepFailed : Exception
    {
        public StepFailed(string message) : base(message) { }
    }

    public static class Expect
    {
        /// <summary>Fails the step with <paramref name="failure"/> unless <paramref name="ok"/>: say what is wrong, with what was seen.</summary>
        public static void That(bool ok, string failure) { if (!ok) throw new StepFailed(failure); }

        public static void Equal<T>(T want, T got, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(want, got))
                throw new StepFailed(what + ": got " + Show(got) + ", want " + Show(want));
        }

        public static T NotNull<T>(T value, string what) where T : class
        {
            if (value == null || value is UnityEngine.Object o && o == null) throw new StepFailed(what + ": none");
            return value;
        }

        public static string Show(object v) => v == null ? "null" : Convert.ToString(v, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Waits on a condition, never on a fixed time. Each check runs once a frame; the game keeps its pause state.
    /// </summary>
    public static class Wait
    {
        /// <summary>Until <paramref name="cond"/> holds, at most <paramref name="realSeconds"/> of real time; fails with <paramref name="what"/>.</summary>
        public static IEnumerator Until(Func<bool> cond, float realSeconds, string what)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!cond())
            {
                if (Time.realtimeSinceStartup > end) throw new StepFailed("timed out after " + realSeconds + " s waiting for " + what);
                yield return null;
            }
        }

        /// <summary>Until <paramref name="value"/> gives the same answer for <paramref name="frames"/> frames in a row.</summary>
        public static IEnumerator Stable(Func<string> value, int frames, float realSeconds, string what)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            string last = null;
            int same = 0;
            while (same < frames)
            {
                string v = value();
                same = v == last ? same + 1 : 0;
                last = v;
                if (Time.realtimeSinceStartup > end) throw new StepFailed("timed out after " + realSeconds + " s waiting for " + what + " to settle");
                yield return null;
            }
        }

        /// <summary>
        /// Unpauses at <paramref name="speed"/> until <paramref name="cond"/> holds or <paramref name="gameSeconds"/> of game
        /// time pass (then fails with <paramref name="what"/>, or returns when <paramref name="what"/> is null); pauses after.
        /// </summary>
        public static IEnumerator GameTime(float gameSeconds, Func<bool> cond = null, string what = null, int speed = 3) =>
            GameTime(gameSeconds, cond, what == null ? null : (Func<string>)(() => what), speed);

        /// <summary>As above, with the failure's text made when it fails (to show the state at that moment).</summary>
        public static IEnumerator GameTime(float gameSeconds, Func<bool> cond, Func<string> what, int speed = 3)
        {
            SpeedControlScreen.Instance.SetSpeed(speed - 1);
            Kit.Unpause();
            float t0 = GameClock.Instance.GetTime();
            // Real-time guard: a slow game must not hang the run (game time runs about 3x at speed 3).
            float realEnd = Time.realtimeSinceStartup + 60f + gameSeconds * 2f;
            try
            {
                while (cond == null || !cond())
                {
                    if (GameClock.Instance.GetTime() - t0 >= gameSeconds)
                    {
                        if (cond != null && what != null) throw new StepFailed("not within " + gameSeconds + " s of game time: " + what());
                        yield break;
                    }
                    if (Time.realtimeSinceStartup > realEnd)
                    {
                        throw new StepFailed((SpeedControlScreen.Instance.IsPaused ? "the game was paused by something else (a message or dialog?): " : "the game ran too slowly: ")
                            + (GameClock.Instance.GetTime() - t0).ToString("0", CultureInfo.InvariantCulture) + " of " + gameSeconds + " s of game time passed");
                    }
                    yield return null;
                }
            }
            finally
            {
                Kit.Pause();
            }
        }
    }

    internal sealed class StepBinding
    {
        public StepKind Kind;
        public string Expression;
        public Regex Pattern;
        public List<Func<string, object>> Converters = new List<Func<string, object>>();
        public MethodInfo Method;
    }

    internal sealed class StepMatch
    {
        public StepBinding Binding;
        public object[] Args;
    }

    public static class StepRegistry
    {
        private static readonly Dictionary<string, KeyValuePair<string, Func<string, object>>> ParameterTypes =
            new Dictionary<string, KeyValuePair<string, Func<string, object>>>
            {
                ["int"] = new KeyValuePair<string, Func<string, object>>(@"(-?\d+)", s => int.Parse(s, CultureInfo.InvariantCulture)),
                ["float"] = new KeyValuePair<string, Func<string, object>>(@"(-?\d*\.?\d+)", s => float.Parse(s, CultureInfo.InvariantCulture)),
                ["word"] = new KeyValuePair<string, Func<string, object>>(@"([^\s]+)", s => s),
                ["string"] = new KeyValuePair<string, Func<string, object>>("(\"[^\"]*\"|'[^']*')", s => s.Substring(1, s.Length - 2)),
                ["building"] = new KeyValuePair<string, Func<string, object>>(@"(.+?)", s => Names.Building(s)),
                ["element"] = new KeyValuePair<string, Func<string, object>>(@"(.+?)", s => Names.Element(s)),
                ["item"] = new KeyValuePair<string, Func<string, object>>(@"(.+?)", s => Names.Item(s)),
                [""] = new KeyValuePair<string, Func<string, object>>(@"(.*)", s => s),
            };

        /// <summary>Adds a parameter type for expressions, as {name}; call it from a static constructor of a step class.</summary>
        public static void AddParameterType(string name, string regex, Func<string, object> convert) =>
            ParameterTypes[name] = new KeyValuePair<string, Func<string, object>>("(" + regex + ")", convert);

        private static List<StepBinding> bindings;

        internal static List<StepBinding> All(Assembly asm)
        {
            if (bindings != null) return bindings;
            bindings = new List<StepBinding>();
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (Type t in types)
            {
                MethodInfo[] methods;
                try { methods = t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
                catch (Exception) { continue; }   // a type naming the mod's types while the mod is not loaded
                foreach (MethodInfo m in methods)
                    foreach (StepAttribute a in m.GetCustomAttributes(typeof(StepAttribute), false))
                    {
                        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                        bindings.Add(Compile(a, m));
                    }
            }
            return bindings;
        }

        private static StepBinding Compile(StepAttribute a, MethodInfo m)
        {
            var b = new StepBinding { Kind = a.Kind, Expression = a.Expression, Method = m };
            string e = a.Expression;
            if (e.StartsWith("^") && e.EndsWith("$"))
            {
                b.Pattern = new Regex(e, RegexOptions.CultureInvariant);
                foreach (ParameterInfo p in m.GetParameters())
                    if (p.ParameterType != typeof(DataTable) && p.ParameterType != typeof(DocString))
                        b.Converters.Add(s => Convert.ChangeType(s, p.ParameterType, CultureInfo.InvariantCulture));
                return b;
            }
            var rx = new StringBuilder("^");
            for (int i = 0; i < e.Length; i++)
            {
                char c = e[i];
                if (c == '\\' && i + 1 < e.Length)
                {
                    rx.Append(Regex.Escape(e[++i].ToString()));
                }
                else if (c == '{')
                {
                    int close = e.IndexOf('}', i);
                    string name = e.Substring(i + 1, close - i - 1);
                    if (!ParameterTypes.TryGetValue(name, out var pt))
                        throw new Exception("unknown parameter type {" + name + "} in step \"" + e + "\" (" + m.DeclaringType.Name + "." + m.Name + ")");
                    rx.Append(pt.Key);
                    b.Converters.Add(pt.Value);
                    i = close;
                }
                else if (c == '(')
                {
                    int close = e.IndexOf(')', i);
                    rx.Append("(?:").Append(Regex.Escape(e.Substring(i + 1, close - i - 1))).Append(")?");
                    i = close;
                }
                else if (char.IsLetterOrDigit(c) && WordAt(e, i, out string word, out int end) && end < e.Length && e[end] == '/')
                {
                    // word/word/word: alternatives
                    var alts = new List<string> { word };
                    while (end < e.Length && e[end] == '/')
                    {
                        WordAt(e, end + 1, out string next, out int nextEnd);
                        alts.Add(next);
                        end = nextEnd;
                    }
                    rx.Append("(?:").Append(string.Join("|", alts.Select(Regex.Escape).ToArray())).Append(')');
                    i = end - 1;
                }
                else
                {
                    rx.Append(Regex.Escape(c.ToString()));
                }
            }
            rx.Append('$');
            b.Pattern = new Regex(rx.ToString(), RegexOptions.CultureInvariant);
            return b;
        }

        private static bool WordAt(string s, int i, out string word, out int end)
        {
            end = i;
            while (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] == '\'' || s[end] == '-')) end++;
            word = s.Substring(i, end - i);
            return word.Length > 0;
        }

        /// <summary>The one binding matching <paramref name="step"/>, with its arguments; null when none; throws when several match.</summary>
        internal static StepMatch Find(Assembly asm, GherkinStep step)
        {
            StepMatch found = null;
            foreach (StepBinding b in All(asm))
            {
                Match m = b.Pattern.Match(step.Text);
                if (!m.Success) continue;
                var args = new List<object>();
                try
                {
                    for (int g = 1; g < m.Groups.Count && g - 1 < b.Converters.Count; g++)
                        args.Add(b.Converters[g - 1](m.Groups[g].Value));
                }
                catch (Exception e) when (e is StepFailed || e is FormatException || e is InvalidCastException || e is OverflowException)
                {
                    continue;   // the text matched but is not a value of the type ({building} on a longer phrase)
                }
                // Only matches whose values convert compete, as with Cucumber expressions' typed parameters.
                if (found != null)
                    throw new Exception("ambiguous step \"" + step.Text + "\": \"" + found.Binding.Expression + "\" and \"" + b.Expression + "\"");
                ParameterInfo[] ps = b.Method.GetParameters();
                if (ps.Length > args.Count && ps[args.Count].ParameterType == typeof(DataTable)) args.Add(new DataTable(step.Table));
                else if (ps.Length > args.Count && ps[args.Count].ParameterType == typeof(DocString)) args.Add(new DocString(step.DocString));
                if (ps.Length != args.Count)
                    throw new Exception("step \"" + b.Expression + "\": " + b.Method.DeclaringType.Name + "." + b.Method.Name + " takes " + ps.Length + " parameters, the expression gives " + args.Count);
                found = new StepMatch { Binding = b, Args = args.ToArray() };
            }
            return found;
        }

        /// <summary>A stub to paste into a step file for an undefined step.</summary>
        internal static string Snippet(GherkinStep step)
        {
            string expr = Regex.Replace(step.Text, "\"[^\"]*\"", "{string}");
            expr = Regex.Replace(expr, @"(?<![\w.])-?\d+\.\d+(?![\w.])", "{float}");
            expr = Regex.Replace(expr, @"(?<![\w.])-?\d+(?![\w.])", "{int}");
            return "[" + step.Kind + "(\"" + expr.Replace("\"", "\\\"") + "\")]";
        }
    }

    /// <summary>Game names as a player reads them, to the game's objects.</summary>
    public static class Names
    {
        public static string Plain(string s) => STRINGS.UI.StripLinkFormatting(s ?? "").Trim();

        public static BuildingDef Building(string name)
        {
            BuildingDef d = Assets.BuildingDefs.FirstOrDefault(b => string.Equals(Plain(b.Name), name, StringComparison.OrdinalIgnoreCase))
                ?? Assets.BuildingDefs.FirstOrDefault(b => b.PrefabID == name);
            if (d == null) throw new StepFailed("no building called \"" + name + "\"");
            return d;
        }

        public static Element Element(string name)
        {
            Element e = ElementLoader.elements.FirstOrDefault(x => string.Equals(Plain(x.name), name, StringComparison.OrdinalIgnoreCase))
                ?? ElementLoader.elements.FirstOrDefault(x => string.Equals(x.id.ToString(), name, StringComparison.OrdinalIgnoreCase));
            if (e == null) throw new StepFailed("no element called \"" + name + "\"");
            return e;
        }

        /// <summary>A prefab that is not a building (food, items, critters...), by the name the game shows, as its tag.</summary>
        public static Tag Item(string name)
        {
            KPrefabID byId = Assets.Prefabs.FirstOrDefault(x => x != null && x.PrefabTag.Name == name);
            if (byId != null) return byId.PrefabTag;
            List<KPrefabID> named = Assets.Prefabs.Where(x => x != null && x.GetComponent<Building>() == null
                && string.Equals(Plain(x.GetProperName()), name, StringComparison.OrdinalIgnoreCase)).ToList();
            // Every food has a compost copy with the same name (CompostBasicPlantFood beside BasicPlantFood).
            List<KPrefabID> notCompost = named.Where(x => !x.HasTag(GameTags.Compostable)).ToList();
            if (named.Count > 1 && notCompost.Count > 0) named = notCompost;
            if (named.Count == 0) throw new StepFailed("no item called \"" + name + "\"");
            if (named.Count > 1)
                throw new StepFailed("several items are called \"" + name + "\" (" + string.Join(", ", named.Select(x => x.PrefabTag.Name).ToArray()) + "): use the id");
            return named[0].PrefabTag;
        }
    }
}
