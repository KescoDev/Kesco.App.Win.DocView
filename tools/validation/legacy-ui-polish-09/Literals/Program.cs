using System.Text.Json;
using DocView.Presentation.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length is not (2 or 3) || args.Length == 3 && args[2] != "--mark-reviewed") return 2;
string root = Path.GetFullPath(args[0]);
using var ownership = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs/tasks/non-fax-completion-r2-ownership-2026-10-10.json")));
var rows = new List<object>();
foreach (var entry in ownership.RootElement.GetProperty("B").GetProperty("existing_product_files").EnumerateArray())
{
    string path = entry.GetString()!;
    if (!path.StartsWith("src/DocView.Presentation.Wpf/", StringComparison.Ordinal) || !path.EndsWith(".cs", StringComparison.Ordinal)) continue;
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, path)));
    if (args.Length == 3)
    {
        var rewritten = new ReviewedCaptionMarker().Visit(tree.GetRoot())!;
        File.WriteAllText(Path.Combine(root, path), rewritten.ToFullString(), new System.Text.UTF8Encoding(false));
        tree = CSharpSyntaxTree.ParseText(rewritten.ToFullString());
    }
    foreach (var literal in tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>().Where(x => x.IsKind(SyntaxKind.StringLiteralExpression)))
    {
        string text = literal.Token.ValueText;
        if (!text.Any(c => c is >= '\u0400' and <= '\u04ff')) continue;
        var assignment = literal.Ancestors().OfType<AssignmentExpressionSyntax>().FirstOrDefault();
        string property = assignment?.Left.ToString().Split('.').Last() ?? "";
        var invocation = literal.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault();
        string method = invocation?.Expression.ToString() ?? "";
        bool candidate = property is "Text" or "Content" or "Header" or "Title" or "ToolTip"
            || method.EndsWith("Button") || method.EndsWith("Label") || method.EndsWith("ReadonlyLine")
            || method.EndsWith("Name") || method.EndsWith("SetStatic") || method.EndsWith("ColorChoice") || method.EndsWith("FontFlag");
        rows.Add(new { Path = path, Line = tree.GetLineSpan(literal.Span).StartLinePosition.Line + 1, Source = text,
            Property = property, Method = method, StaticUiCandidate = candidate,
            English = UiTextCatalog.Translate(text, "en"), Estonian = UiTextCatalog.Translate(text, "et"),
            MissingEnglish = UiTextCatalog.Translate(text, "en") == text, MissingEstonian = UiTextCatalog.Translate(text, "et") == text });
    }
}
File.WriteAllText(args[1], JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(rows.Count); return 0;

// Opt in only syntax-identifiable literals already reviewed in the existing catalog. No runtime discovery.
sealed class ReviewedCaptionMarker : CSharpSyntaxRewriter
{
    public override SyntaxNode? VisitInvocationExpression(InvocationExpressionSyntax node)
    {
        if (node.Expression.ToString() == "FeatureUi.Grid" && node.ArgumentList.Arguments.Skip(1).Any()
            && node.ArgumentList.Arguments.Skip(1).All(x => x.Expression is TupleExpressionSyntax tuple
                && tuple.Arguments[0].Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)))
            node = node.WithExpression(SyntaxFactory.ParseExpression("FeatureVisuals.SourceGrid"));
        return base.VisitInvocationExpression(node);
    }
    public override SyntaxNode? VisitConstructorDeclaration(ConstructorDeclarationSyntax node)
    {
        var updated = (ConstructorDeclarationSyntax)base.VisitConstructorDeclaration(node)!;
        if (updated.Body is not null && updated.Initializer?.ArgumentList.Arguments.Any(x => Known(x.Expression)) == true
            && updated.Parent is ClassDeclarationSyntax type && type.BaseList?.Types.Any(x => x.Type.ToString() == "OwnedFeatureWindow") == true
            && !updated.Body.ToString().Contains("Mark(this, Window.TitleProperty", StringComparison.Ordinal))
            return updated.WithBody(updated.Body.WithStatements(updated.Body.Statements.Insert(0,
                SyntaxFactory.ParseStatement("DesktopLanguagePresentation.Mark(this, Window.TitleProperty);").WithLeadingTrivia(SyntaxFactory.Whitespace("        ")).WithTrailingTrivia(SyntaxFactory.EndOfLine("\r\n")))));
        return updated;
    }
    public override SyntaxNode? VisitBlock(BlockSyntax node)
    {
        var updated = (BlockSyntax)base.VisitBlock(node)!;
        var statements = new List<StatementSyntax>();
        foreach (var statement in updated.Statements)
        {
            if (statement is BlockSyntax nested && nested.Statements.All(x => x is ExpressionStatementSyntax expression
                && (expression.Expression is AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "Title" } }
                    || expression.Expression.ToString().StartsWith("DesktopLanguagePresentation.Mark(this, Window.TitleProperty", StringComparison.Ordinal))))
            {
                statements.AddRange(nested.Statements.Where((x, index) => index == 0 || index == 1).Select(x => x.WithLeadingTrivia(statement.GetLeadingTrivia())));
            }
            else statements.Add(statement);
        }
        // Canonicalize only consecutive duplicate static-title marks introduced by this tool.
        for (int i = statements.Count - 1; i > 0; i--)
            if (statements[i].ToString().StartsWith("DesktopLanguagePresentation.Mark(this, Window.TitleProperty", StringComparison.Ordinal)
                && statements[i - 1].ToString() == statements[i].ToString()) statements.RemoveAt(i);
        return updated.WithStatements(SyntaxFactory.List(statements));
    }
    private static bool Known(ExpressionSyntax source) => source is LiteralExpressionSyntax literal
        && literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.ValueText.Any(c => c is >= '\u0400' and <= '\u04ff')
        && UiTextCatalog.Translate(literal.Token.ValueText, "en") != literal.Token.ValueText
        && UiTextCatalog.Translate(literal.Token.ValueText, "et") != literal.Token.ValueText;
    public override SyntaxNode? VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
    {
        var updated = (ObjectCreationExpressionSyntax)base.VisitObjectCreationExpression(node)!;
        if (node.Ancestors().OfType<InvocationExpressionSyntax>().Any(x => x.Expression.ToString() is "DialogCaptions.Static" or "LegacyParityVisuals.ActionButton")) return updated;
        string type = node.Type.ToString();
        string? property = type switch { "TextBlock" => "Text", "Label" or "CheckBox" or "RadioButton" or "ComboBoxItem" or "Button" => "Content", "MenuItem" or "GroupBox" or "DataGridTextColumn" or "DataGridCheckBoxColumn" => "Header", _ => null };
        if (property is null || node.Initializer is null || !node.Initializer.Expressions.OfType<AssignmentExpressionSyntax>().Any(x => x.Left.ToString() == property && Known(x.Right))) return updated;
        string owner = property == "Text" ? "TextBlock" : property == "Header" ? "HeaderedItemsControl" : "ContentControl";
        // Fully qualify header dependency property, since some views don't import primitives.
        if (property == "Header") owner = type == "GroupBox" ? "System.Windows.Controls.HeaderedContentControl"
            : type.StartsWith("DataGrid", StringComparison.Ordinal) ? "System.Windows.Controls.DataGridColumn" : "System.Windows.Controls.HeaderedItemsControl";
        return SyntaxFactory.ParseExpression($"DialogCaptions.Static({updated.WithoutTrivia()}, {owner}.{property}Property)").WithTriviaFrom(updated);
    }
    public override SyntaxNode? VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax node)
    {
        string? type = node.Ancestors().OfType<VariableDeclarationSyntax>().FirstOrDefault()?.Type.ToString();
        if (type is not ("TextBlock" or "CheckBox" or "RadioButton" or "Button" or "GroupBox") || node.Initializer is null) return base.VisitImplicitObjectCreationExpression(node);
        string property = type == "TextBlock" ? "Text" : type == "GroupBox" ? "Header" : "Content";
        if (!node.Initializer.Expressions.OfType<AssignmentExpressionSyntax>().Any(x => x.Left.ToString() == property && Known(x.Right))) return base.VisitImplicitObjectCreationExpression(node);
        string owner = type == "TextBlock" ? "TextBlock" : type == "GroupBox" ? "System.Windows.Controls.HeaderedContentControl" : "ContentControl";
        return SyntaxFactory.ParseExpression($"DialogCaptions.Static(new {type}{node.ArgumentList}{node.Initializer}, {owner}.{property}Property)").WithTriviaFrom(node);
    }
    public override SyntaxNode? VisitExpressionStatement(ExpressionStatementSyntax node)
    {
        if (node.Expression is AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "Title" } } assignment && Known(assignment.Right)
            && node.Parent is BlockSyntax block && node.Ancestors().OfType<ConstructorDeclarationSyntax>().Any())
        {
            // A block retains statement ordering and constructor signatures; only this literal title is marked.
            if (block.Statements.OfType<ExpressionStatementSyntax>().Any(x => x.Expression.ToString().Contains("Mark(this, TitleProperty", StringComparison.Ordinal)
                || x.Expression.ToString().Contains("Mark(this, Window.TitleProperty", StringComparison.Ordinal))) return node;
            return SyntaxFactory.ParseStatement("{ " + node.WithoutTrivia() + " DesktopLanguagePresentation.Mark(this, Window.TitleProperty); }").WithTriviaFrom(node);
        }
        return base.VisitExpressionStatement(node);
    }
}
