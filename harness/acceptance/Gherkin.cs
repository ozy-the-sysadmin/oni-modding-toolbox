// A reader for Gherkin, Cucumber's language for behaviour specs (https://cucumber.io/docs/gherkin/reference/), in
// English: Feature, Rule, Background, Scenario (Example), Scenario Outline (Scenario Template) with Examples
// (Scenarios), the step keywords Given, When, Then, And, But and *, tags, data tables, doc strings and comments.
// Compiled into the acceptance assembly so that nothing but the game's own assemblies is loaded in the game.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace OniTests.Acceptance
{
    public enum StepKind { Given, When, Then }

    public sealed class GherkinStep
    {
        public string Keyword;      // as written: "Given", "And", "*"...
        public StepKind Kind;       // And, But and * take the kind of the step before them
        public string Text;
        public int Line;
        public List<string[]> Table; // rows of cells, or null
        public string DocString;     // or null
    }

    public sealed class GherkinScenario
    {
        public string Name;
        public int Line;
        public int Index;              // position in the feature, from 1, outlines expanded
        public List<string> Tags = new List<string>();   // the feature's, the rule's, the scenario's and the examples'
        public List<GherkinStep> Background = new List<GherkinStep>();
        public List<GherkinStep> Steps = new List<GherkinStep>();
    }

    public sealed class GherkinFeature
    {
        public string Name;
        public string Path;
        public List<string> Tags = new List<string>();
        public List<GherkinScenario> Scenarios = new List<GherkinScenario>();
    }

    public sealed class GherkinException : Exception
    {
        public GherkinException(string path, int line, string message) : base(path + ":" + line + ": " + message) { }
    }

    public static class Gherkin
    {
        private static readonly string[] StepWords = { "Given ", "When ", "Then ", "And ", "But ", "* " };

        public static GherkinFeature Parse(string text, string path)
        {
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            var feature = new GherkinFeature { Path = path };
            List<string> pendingTags = new List<string>();
            List<string> ruleTags = new List<string>();
            List<GherkinStep> featureBackground = new List<GherkinStep>();
            List<GherkinStep> ruleBackground = null;
            List<GherkinStep> currentSteps = null;   // where steps go now
            GherkinScenario outline = null;           // the outline whose Examples come next
            List<string> examplesTags = null;
            string[] examplesHeader = null;
            GherkinStep lastStep = null;
            bool inExamples = false;
            bool inRule = false;
            int outlineRows = 0;
            System.Action closeOutline = () =>
            {
                if (outline != null && outlineRows == 0)
                    throw new GherkinException(path, outline.Line, "Scenario Outline '" + outline.Name + "' has no Examples rows");
                outline = null;
            };
            int index = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                string line = raw.Trim();
                int no = i + 1;
                if (line.Length == 0 || line.StartsWith("#"))
                {
                    continue;
                }
                if (line.StartsWith("\"\"\"") || line.StartsWith("```"))
                {
                    if (lastStep == null)
                    {
                        throw new GherkinException(path, no, "a doc string must follow a step");
                    }
                    string fence = line.Substring(0, 3);
                    int indent = raw.IndexOf(fence, StringComparison.Ordinal);
                    var doc = new StringBuilder();
                    for (i++; i < lines.Length && lines[i].Trim() != fence; i++)
                    {
                        string l = lines[i];
                        int cut = Math.Min(indent, l.Length - l.TrimStart().Length);
                        doc.Append(doc.Length == 0 ? "" : "\n").Append(l.Substring(cut));
                    }
                    if (i >= lines.Length)
                    {
                        throw new GherkinException(path, no, "doc string not closed");
                    }
                    lastStep.DocString = doc.ToString();
                    continue;
                }
                if (line.StartsWith("@"))
                {
                    foreach (string t in line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (t.StartsWith("#"))
                        {
                            break;
                        }
                        pendingTags.Add(t.Substring(1));
                    }
                    continue;
                }
                if (line.StartsWith("|"))
                {
                    string[] cells = Cells(line);
                    if (inExamples)
                    {
                        if (examplesHeader == null)
                        {
                            examplesHeader = cells;
                            continue;
                        }
                        feature.Scenarios.Add(Expand(outline, examplesHeader, cells, examplesTags, ++index, no));
                        outlineRows++;
                        continue;
                    }
                    if (lastStep == null)
                    {
                        throw new GherkinException(path, no, "a table must follow a step");
                    }
                    (lastStep.Table ?? (lastStep.Table = new List<string[]>())).Add(cells);
                    continue;
                }
                string kw = Keyword(line, out string rest);
                switch (kw)
                {
                    case "Feature":
                        feature.Name = rest;
                        feature.Tags.AddRange(pendingTags);
                        pendingTags.Clear();
                        currentSteps = null;
                        break;
                    case "Rule":
                        inRule = true;
                        ruleTags = new List<string>(pendingTags);
                        pendingTags.Clear();
                        ruleBackground = null;
                        currentSteps = null;
                        closeOutline();
                        inExamples = false;
                        break;
                    case "Background":
                        // Before any scenario it is the feature's; after a Rule line, that rule's.
                        if (!inRule && feature.Scenarios.Count == 0 && outline == null)
                        {
                            currentSteps = featureBackground;
                        }
                        else
                        {
                            ruleBackground = new List<GherkinStep>();
                            currentSteps = ruleBackground;
                        }
                        lastStep = null;
                        inExamples = false;
                        break;
                    case "Scenario":
                    case "Example":
                    case "Scenario Outline":
                    case "Scenario Template":
                        closeOutline();
                        var sc = new GherkinScenario { Name = rest, Line = no };
                        sc.Tags.AddRange(feature.Tags);
                        sc.Tags.AddRange(ruleTags);
                        sc.Tags.AddRange(pendingTags);
                        pendingTags.Clear();
                        sc.Background.AddRange(featureBackground);
                        if (ruleBackground != null)
                        {
                            sc.Background.AddRange(ruleBackground);
                        }
                        currentSteps = sc.Steps;
                        lastStep = null;
                        inExamples = false;
                        if (kw == "Scenario" || kw == "Example")
                        {
                            sc.Index = ++index;
                            feature.Scenarios.Add(sc);
                        }
                        else
                        {
                            outline = sc;
                            outlineRows = 0;
                        }
                        break;
                    case "Examples":
                    case "Scenarios":
                        if (outline == null)
                        {
                            throw new GherkinException(path, no, "Examples without a Scenario Outline");
                        }
                        examplesTags = new List<string>(pendingTags);
                        pendingTags.Clear();
                        examplesHeader = null;
                        inExamples = true;
                        currentSteps = null;
                        lastStep = null;
                        break;
                    case "step":
                        if (currentSteps == null)
                        {
                            throw new GherkinException(path, no, "a step outside a Scenario or Background");
                        }
                        string word = line.Substring(0, line.Length - rest.Length).Trim();
                        StepKind kind;
                        if (word == "Given") kind = StepKind.Given;
                        else if (word == "When") kind = StepKind.When;
                        else if (word == "Then") kind = StepKind.Then;
                        else if (currentSteps.Count > 0) kind = currentSteps[currentSteps.Count - 1].Kind;
                        else if (currentSteps != featureBackground && currentSteps != ruleBackground && featureBackground.Count > 0) kind = featureBackground.Last().Kind;
                        else kind = StepKind.Given;
                        lastStep = new GherkinStep { Keyword = word, Kind = kind, Text = rest.Trim(), Line = no };
                        currentSteps.Add(lastStep);
                        break;
                    default:
                        // Free text: a description under Feature, Rule, Scenario or Examples.
                        if (lastStep != null || inExamples && examplesHeader != null)
                        {
                            throw new GherkinException(path, no, "unexpected text: " + line);
                        }
                        break;
                }
            }
            closeOutline();
            if (feature.Name == null)
            {
                throw new GherkinException(path, 1, "no Feature: line");
            }
            return feature;
        }

        private static string Keyword(string line, out string rest)
        {
            foreach (string k in new[] { "Scenario Outline", "Scenario Template", "Feature", "Rule", "Background", "Scenario", "Example", "Examples", "Scenarios" })
            {
                if (line.StartsWith(k + ":", StringComparison.Ordinal))
                {
                    rest = line.Substring(k.Length + 1).Trim();
                    return k;
                }
            }
            foreach (string w in StepWords)
            {
                if (line.StartsWith(w, StringComparison.Ordinal))
                {
                    rest = line.Substring(w.Length);
                    return "step";
                }
            }
            rest = line;
            return "";
        }

        private static string[] Cells(string line)
        {
            var cells = new List<string>();
            var cell = new StringBuilder();
            string body = line.Trim();
            for (int i = 1; i < body.Length; i++)
            {
                char c = body[i];
                if (c == '\\' && i + 1 < body.Length)
                {
                    char n = body[++i];
                    cell.Append(n == 'n' ? '\n' : n);
                }
                else if (c == '|')
                {
                    cells.Add(cell.ToString().Trim());
                    cell.Clear();
                }
                else
                {
                    cell.Append(c);
                }
            }
            return cells.ToArray();
        }

        private static GherkinScenario Expand(GherkinScenario outline, string[] header, string[] row, List<string> tags, int index, int line)
        {
            Func<string, string> sub = s =>
            {
                if (s == null) return null;
                for (int k = 0; k < header.Length && k < row.Length; k++) s = s.Replace("<" + header[k] + ">", row[k]);
                return s;
            };
            var sc = new GherkinScenario { Name = sub(outline.Name), Line = line, Index = index };
            sc.Tags.AddRange(outline.Tags);
            sc.Tags.AddRange(tags);
            sc.Background.AddRange(outline.Background);
            foreach (GherkinStep st in outline.Steps)
            {
                sc.Steps.Add(new GherkinStep
                {
                    Keyword = st.Keyword, Kind = st.Kind, Text = sub(st.Text), Line = st.Line, DocString = sub(st.DocString),
                    Table = st.Table?.Select(r => r.Select(sub).ToArray()).ToList(),
                });
            }
            if (sc.Name == outline.Name)
            {
                sc.Name += " (" + string.Join(", ", row) + ")";
            }
            return sc;
        }
    }
}
