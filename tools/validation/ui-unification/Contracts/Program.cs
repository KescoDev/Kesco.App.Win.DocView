using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Source contract audit, not a test that repeats visual constants. Covers all 57 assigned files.
if (args.Length != 3) return 2;
string root = Path.GetFullPath(args[0]), baseline = args[1], output = Path.GetFullPath(args[2]);
using var whitelist = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs/tasks/ui-unification-a-whitelist-2026-10-08.json")));
var rows = new List<object>(); bool success = true;
foreach (var entry in whitelist.RootElement.GetProperty("existing_files").EnumerateArray())
{
    string path = entry.GetString()!;
    var before = CSharpSyntaxTree.ParseText(await Git("show", baseline + ":" + path));
    var currentText = File.ReadAllText(Path.Combine(root, path));
    var after = CSharpSyntaxTree.ParseText(currentText);
    var left = Contracts(before); var right = Contracts(after);
    bool equal = left.SequenceEqual(right); success &= equal;
    rows.Add(new
    {
        Path = path,
        Preserved = equal,
        ContractCount = left.Length,
        SourceSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(currentText))),
        ContractSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", right))))
    });
}
File.WriteAllText(output, JsonSerializer.Serialize(new { Baseline = baseline, Success = success, Files = rows }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(new { Success = success, Files = rows.Count }));
return success ? 0 : 1;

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
    return tree.GetRoot().DescendantNodes().Select(node => node switch
    {
        LambdaExpressionSyntax lambda => "lambda:" + Tokens(lambda),
        ConstructorDeclarationSyntax constructor => "constructor:" + constructor.Identifier.Text + Tokens(constructor.ParameterList),
        AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.AddAssignmentExpression) => "event:" + Tokens(assignment),
        AssignmentExpressionSyntax assignment when assignment.Left.ToString().Split('.').Last() is "IsDefault" or "IsCancel" or "Command" or "CommandParameter" => "input:" + Tokens(assignment),
        InvocationExpressionSyntax invocation when invocation.Expression.ToString().EndsWith(".SetBinding", StringComparison.Ordinal) => "binding:" + Tokens(invocation),
        _ => null
    }).OfType<string>().Order(StringComparer.Ordinal).ToArray();
}
