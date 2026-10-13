using System.Diagnostics;
using System.Text;
using DocView.DataAccess;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.SqlServer.TransactSql.ScriptDom;

bool write = args.Contains("--write");
string? baseline = args.FirstOrDefault(a => a.StartsWith("--verify-baseline="))?["--verify-baseline=".Length..];
string root = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--")) ?? ".");
var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false };
if (baseline is null) { start.ArgumentList.Add("ls-files"); start.ArgumentList.Add("-z"); }
else
{
    foreach (string argument in new[] { "diff", "--name-only", "--diff-filter=M", "-z", baseline, "--", "src", "tests", "tools" })
        start.ArgumentList.Add(argument);
}
using var process = Process.Start(start)!;
string listing = process.StandardOutput.ReadToEnd(); process.WaitForExit();
if (process.ExitCode != 0) throw new InvalidOperationException("Git inventory failed.");
int files = 0, queries = 0, changes = 0;
foreach (string relative in listing.Split('\0', StringSplitOptions.RemoveEmptyEntries))
{
    if (!relative.StartsWith("src/") && !relative.StartsWith("tests/") && !relative.StartsWith("tools/")) continue;
    if (Path.GetFileName(relative) == "DocumentEditingHostService.cs") continue;
    if (!relative.EndsWith(".cs") && !relative.EndsWith(".sql")) continue;
    string path = Path.Combine(root, relative);
    string source = File.ReadAllText(path);
    if (baseline is not null)
    {
        if (relative.StartsWith("src/DocView.DataAccess/")) continue; // The execution boundary has intentional functional edits.
        var git = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false };
        git.ArgumentList.Add("show"); git.ArgumentList.Add(baseline + ":" + relative);
        using var read = Process.Start(git)!;
        string original = read.StandardOutput.ReadToEnd(); read.WaitForExit();
        if (read.ExitCode != 0) throw new InvalidOperationException("Missing baseline: " + relative);
        bool equal = relative.EndsWith(".sql") ? Signature(original) == Signature(source)
            : relative.StartsWith("tests/") ? string.Join("\n", SqlValues(original)) == string.Join("\n", SqlValues(source))
            : Normalize(original) == Normalize(source);
        if (!equal)
        {
            string diagnostics = Path.Combine(Path.GetTempPath(), "docview-sqlformat-baseline-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(diagnostics);
            File.WriteAllText(Path.Combine(diagnostics, "original.txt"), relative.EndsWith(".sql") ? Signature(original) : Normalize(original));
            File.WriteAllText(Path.Combine(diagnostics, "current.txt"), relative.EndsWith(".sql") ? Signature(source) : Normalize(source));
            throw new InvalidOperationException("Baseline SQL/source semantics changed: " + relative + "; diagnostics: " + diagnostics);
        }
        files++;
        continue;
    }
    string result;
    if (relative.EndsWith(".sql")) { queries++; result = SqlTextFormatting.Format(source); }
    else
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var edits = new List<(int Start, int Length, string Value)>();
        foreach (var expression in tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>())
        {
            if (edits.Any(edit => expression.SpanStart >= edit.Start && expression.Span.End <= edit.Start + edit.Length)) continue;
            if (!Value(expression, out string value, out var slots) || !LooksLikeSql(value)) continue;
            queries++;
            string formatted = SqlTextFormatting.Format(value);
            if (formatted == value && expression is LiteralExpressionSyntax literal && literal.Token.Text.StartsWith("\"\"\"")) continue;
            // Leave one-word/fragments without actual SQL structure in their original C# notation.
            if (!formatted.Contains('\n') && formatted == value) continue;
            int line = source.LastIndexOf('\n', Math.Max(0, expression.SpanStart - 1)) + 1;
            string indent = new(source[line..].TakeWhile(c => c is ' ' or '\t').ToArray());
            indent += "    ";
            string replacement = Raw(formatted, slots, indent);
            var generated = SyntaxFactory.ParseExpression(replacement);
            if (generated.ContainsDiagnostics || !Value(generated, out string roundTrip, out var roundTripSlots)
                || !slots.SequenceEqual(roundTripSlots) || Signature(value) != Signature(roundTrip))
                throw new InvalidOperationException("SQL/C# round-trip regression at " + relative);
            edits.Add((expression.SpanStart, expression.Span.Length, replacement));
        }
        var buffer = new StringBuilder(source);
        foreach (var edit in edits.OrderByDescending(edit => edit.Start)) buffer.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Value);
        result = buffer.ToString();
        if (edits.Count > 0 && CSharpSyntaxTree.ParseText(result).GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error)
            > tree.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error)) throw new InvalidOperationException("C# syntax regression: " + relative);
    }
    if (source == result) continue;
    files++; changes++;
    Console.WriteLine(relative);
    if (write)
    {
        bool bom = File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 239, 187, 191 });
        File.WriteAllText(path, result, new UTF8Encoding(bom));
    }
}
Console.WriteLine(baseline is not null ? $"Baseline semantics verified: {files} files; baseline: {baseline}"
    : $"SQL candidates: {queries}; changed files: {files}; mode: {(write ? "write" : "check")}");
return !write && changes > 0 ? 1 : 0;

static bool LooksLikeSql(string value)
{
    var parser = new TSql160Parser(true);
    var tokens = parser.GetTokenStream(new StringReader(value), out var errors)
        .Where(t => t.TokenType is not TSqlTokenType.WhiteSpace and not TSqlTokenType.EndOfFile
            and not TSqlTokenType.SingleLineComment and not TSqlTokenType.MultilineComment)
        .SkipWhile(t => t.TokenType == TSqlTokenType.Semicolon).ToArray();
    if (errors.Count > 0 || tokens.Length < 2 || !tokens[0].IsKeyword()) return false;
    if (tokens[0].Text.ToUpperInvariant() is not ("SELECT" or "INSERT" or "UPDATE" or "DELETE" or "DECLARE"
        or "WITH" or "IF" or "EXEC" or "EXECUTE" or "BEGIN" or "SET" or "CREATE" or "ALTER" or "DROP")) return false;
    parser.Parse(new StringReader(value), out errors);
    // A complete statement is identified by the parser; partial concatenated SQL uses SQL lexical markers.
    return errors.Count == 0 || tokens.Any(t => t.TokenType == TSqlTokenType.Variable || t.IsKeyword()
        && t.Text.ToUpperInvariant() is "FROM" or "INTO" or "WHERE" or "TABLE" or "PROCEDURE");
}

static bool Value(ExpressionSyntax expression, out string value, out List<string> slots)
{
    slots = []; value = "";
    if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
    { value = literal.Token.ValueText; return true; }
    if (expression is BinaryExpressionSyntax binary && binary.IsKind(SyntaxKind.AddExpression)
        && Value(binary.Left, out string left, out var leftSlots) && leftSlots.Count == 0
        && Value(binary.Right, out string right, out var rightSlots) && rightSlots.Count == 0)
    { value = left + right; return true; }
    if (expression is InterpolatedStringExpressionSyntax interpolation)
    {
        var buffer = new StringBuilder();
        foreach (var part in interpolation.Contents)
        {
            if (part is InterpolatedStringTextSyntax text)
            {
                string decoded = text.TextToken.ValueText;
                if (!interpolation.StringStartToken.Text.Contains("\"\"\"")) decoded = decoded.Replace("{{", "{").Replace("}}", "}");
                buffer.Append(decoded);
            }
            else if (part is InterpolationSyntax slot)
            { buffer.Append("__DOCVIEW_SQL_SLOT_").Append(slots.Count).Append("__"); slots.Add(slot.Expression.ToString() + slot.AlignmentClause + slot.FormatClause); }
        }
        value = buffer.ToString(); return true;
    }
    return false;
}

static string Raw(string value, List<string> slots, string indent)
{
    int quotes = Math.Max(3, MaxRun(value, '"') + 1);
    int braces = Math.Max(2, Math.Max(MaxRun(value, '{'), MaxRun(value, '}')) + 1);
    string dollars = slots.Count == 0 ? "" : new string('$', braces);
    for (int i = 0; i < slots.Count; i++)
        value = value.Replace("__DOCVIEW_SQL_SLOT_" + i + "__", new string('{', braces) + slots[i] + new string('}', braces));
    string delimiter = new('"', quotes);
    string body = string.Join("\n", value.Split('\n').Select(line => line.Length == 0 || line == "\r" ? line : indent + line));
    return dollars + delimiter + "\n" + body + "\n" + indent + delimiter;
}

static int MaxRun(string value, char character)
{
    int maximum = 0, run = 0;
    foreach (char current in value) { run = current == character ? run + 1 : 0; maximum = Math.Max(maximum, run); }
    return maximum;
}

static string Signature(string value)
{
    var tokens = new TSql160Parser(true).GetTokenStream(new StringReader(value), out var errors)
        .Where(t => t.TokenType is not TSqlTokenType.WhiteSpace and not TSqlTokenType.EndOfFile).ToArray();
    if (errors.Count != 0) return value;
    var result = new StringBuilder();
    result.Append(value.Length > 0 && char.IsWhiteSpace(value[0])).Append(':');
    for (int i = 0; i < tokens.Length; i++)
    {
        result.Append((int)tokens[i].TokenType).Append(':').Append(tokens[i].Text.Length).Append(':').Append(tokens[i].Text).Append('|');
        if (i > 0 && tokens[i].Text.All(c => "=<>!~+-*/%|&^:".Contains(c))
            && tokens[i - 1].Text.All(c => "=<>!~+-*/%|&^:".Contains(c)))
            result.Append(tokens[i - 1].Offset + tokens[i - 1].Text.Length == tokens[i].Offset);
    }
    return result.Append(':').Append(value.Length > 0 && char.IsWhiteSpace(value[^1])).ToString();
}

static List<(ExpressionSyntax Node, string Canonical)> SqlExpressions(string source)
{
    var result = new List<(ExpressionSyntax, string)>();
    foreach (var expression in CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<ExpressionSyntax>())
    {
        if (result.Any(item => item.Item1.Span.Contains(expression.Span))) continue;
        if (Value(expression, out string value, out var slots) && LooksLikeSql(value))
            result.Add((expression, Signature(value) + System.Text.Json.JsonSerializer.Serialize(slots)));
    }
    return result;
}

static IEnumerable<string> SqlValues(string source) => SqlExpressions(source).Select(item => item.Canonical);

static string Normalize(string source)
{
    var root = CSharpSyntaxTree.ParseText(source).GetRoot();
    var values = SqlExpressions(source).ToDictionary(item => item.Node.Span, item => item.Canonical);
    var nodes = root.DescendantNodes().OfType<ExpressionSyntax>().Where(node => values.ContainsKey(node.Span));
    root = root.ReplaceNodes(nodes, (original, _) => SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression,
        SyntaxFactory.Literal(values[original.Span])));
    return string.Join("\n", root.DescendantTokens().Select(token => token.RawKind + ":"
        + (token.IsKind(SyntaxKind.StringLiteralToken) ? token.ValueText : token.Text.Replace("\r\n", "\n"))));
}
