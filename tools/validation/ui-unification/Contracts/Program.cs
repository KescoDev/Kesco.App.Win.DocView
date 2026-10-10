using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Source contract audit, not a test that repeats visual constants. Covers all 57 assigned files.
if (args.Length is not (3 or 4 or 5)) return 2;
string root = Path.GetFullPath(args[0]), baseline = args[1], output = Path.GetFullPath(args[2]);
using var whitelist = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, args.Length >= 4 ? args[3] : "docs/tasks/ui-unification-a-whitelist-2026-10-08.json")));
var paths = args.Length >= 4 ? whitelist.RootElement.GetProperty("B").GetProperty("existing_product_files") : whitelist.RootElement.GetProperty("existing_files");
using var declared = args.Length == 5 ? JsonDocument.Parse(File.ReadAllText(Path.Combine(root, args[4]))) : null;
var rows = new List<object>(); bool success = true;
foreach (var entry in paths.EnumerateArray())
{
    string path = entry.GetString()!;
    if (!path.EndsWith(".cs", StringComparison.Ordinal)) continue;
    var before = CSharpSyntaxTree.ParseText(await Git("show", baseline + ":" + path));
    var currentText = File.ReadAllText(Path.Combine(root, path));
    var after = CSharpSyntaxTree.ParseText(currentText);
    var left = Contracts(before); var right = Contracts(after);
    var removed = Difference(left, right); var added = Difference(right, left);
    bool equal = left.SequenceEqual(right);
    bool acceptedDelta = false;
    if (!equal && declared?.RootElement.TryGetProperty(path, out var delta) == true)
        acceptedDelta = removed.SequenceEqual(delta.GetProperty("Removed").EnumerateArray().Select(x => x.GetString()))
            && added.SequenceEqual(delta.GetProperty("Added").EnumerateArray().Select(x => x.GetString()));
    success &= equal || acceptedDelta;
    rows.Add(new
    {
        Path = path,
        Preserved = equal,
        DeclaredFunctionalDelta = acceptedDelta,
        Removed = removed,
        Added = added,
        ContractCount = left.Length,
        SourceSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(currentText))),
        ContractSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", right))))
    });
}
File.WriteAllText(output, JsonSerializer.Serialize(new { Baseline = baseline, Success = success, Files = rows }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(new { Success = success, Files = rows.Count }));
return success ? 0 : 1;

static string[] Difference(string[] left, string[] right)
{
    var remaining = right.ToList(); var changed = new List<string>();
    foreach (var value in left) if (!remaining.Remove(value)) changed.Add(value);
    return changed.ToArray();
}

async Task<string> Git(params string[] values)
{
    var start = new ProcessStartInfo("git") { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
    foreach (var value in values) start.ArgumentList.Add(value);
    using var process = Process.Start(start)!;
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var read = process.StandardOutput.ReadToEndAsync(deadline.Token);
    await process.WaitForExitAsync(deadline.Token);
    if (process.ExitCode != 0) throw new InvalidDataException("Baseline unavailable.");
    return await read;
}

static string[] Contracts(SyntaxTree tree)
{
    static string Tokens(SyntaxNode node) => string.Join(" ", node.DescendantTokens().Select(x => x.Text));
    return new VisualWrapperNormalizer().Visit(tree.GetRoot())!.DescendantNodes().Select(node => node switch
    {
        LambdaExpressionSyntax lambda => "lambda:" + Tokens(lambda),
        ConstructorDeclarationSyntax constructor => "constructor:" + constructor.Identifier.Text + Tokens(constructor.ParameterList),
        AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.AddAssignmentExpression) => "event:" + Tokens(assignment),
        AssignmentExpressionSyntax assignment when assignment.Left.ToString().Split('.').Last() is "IsDefault" or "IsCancel" or "Command" or "CommandParameter" => "input:" + Tokens(assignment),
        InvocationExpressionSyntax invocation when invocation.Expression.ToString().EndsWith(".SetBinding", StringComparison.Ordinal) => "binding:" + Tokens(invocation),
        _ => null
    }).OfType<string>().Order(StringComparer.Ordinal).ToArray();
}

// Normalize only approved presentation wrappers; never discard an event, command or binding.
sealed class VisualWrapperNormalizer : CSharpSyntaxRewriter
{
    public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
    {
        if (node.Expression.ToString() == "LegacyParityVisuals.ActionButton" && node.ArgumentList.Arguments.Count == 1)
            return Visit(node.ArgumentList.Arguments[0].Expression);
        if (node.Expression.ToString() == "DialogCaptions.Static" && node.ArgumentList.Arguments.Count == 2)
            return Visit(node.ArgumentList.Arguments[0].Expression);
        if (node.Expression.ToString() == "FeatureVisuals.Button")
            node = node.WithExpression(SyntaxFactory.ParseExpression("FeatureUi.Button"));
        if (node.Expression.ToString() == "FeatureVisuals.SourceGrid")
            node = node.WithExpression(SyntaxFactory.ParseExpression("FeatureUi.Grid"));
        // Closed literal accessible-name wrapper adds localization only; preserve every argument.
        if (node.Expression.ToString() == "DialogCaptions.Name" && node.ArgumentList.Arguments.Count == 2 &&
            node.ArgumentList.Arguments[1].Expression.IsKind(SyntaxKind.StringLiteralExpression))
            node = node.WithExpression(SyntaxFactory.ParseExpression("AutomationProperties.SetName"));
        return base.VisitInvocationExpression(node);
    }
}
