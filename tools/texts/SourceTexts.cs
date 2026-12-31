using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Bounding.Texts;

/// <summary>A text the player may see. Gaps stand as {0}, {1} and so on.</summary>
public sealed record SourceText(string Key, string File, int Line);

/// <summary>Something that would stay German in a translated game.</summary>
public sealed record Slip(string File, int Line, string Text, string Remedy);

/// <summary>Reads the texts of the game from its source code, and finds those that cannot be translated the way they are written.</summary>
public sealed partial class SourceTexts
{
    /// <summary>Files whose words nobody reads: names of recordings, shaders, models and the tool for pictures.</summary>
    private static readonly string[] Silent =
    [
        "game/scripts/Inspection.cs", "game/scripts/checks/", "game/scripts/report/ErrorReport.cs", "game/scripts/report/RunLog.cs", "game/scripts/text/Words.cs", "game/scripts/text/Language.cs", "game/scripts/sound/",
        "game/scripts/world/", "game/scripts/vehicles/TankShape.cs", "game/scripts/vehicles/CarrierShape.cs", "game/scripts/vehicles/FightingVehicleShape.cs", "game/scripts/vehicles/AntiAirShape.cs", "game/scripts/vehicles/VehicleModel.cs",
        "game/scripts/operation/StructureModel.cs", "game/scripts/DroneModel.cs", "src/Sim/StateSchema.cs", "src/Sim/StateLayout.cs", "src/Sim/StateStream.cs", "src/Sim/Balance.cs",
        "src/Sim/Trace.cs", "src/Net/", "src/Sim/Campaign/Names.cs",
    ];

    /// <summary>What is called the same in every language.</summary>
    private static readonly string[] Names = ["Deutsch", "English", "Bounding", "BOUNDING", "Guide"];

    /// <summary>Calls whose words are for the engine or for whoever writes the game.</summary>
    private static readonly string[] SilentCalls =
    [
        "Print", "PrintErr", "PushWarning", "PushError", "GetNode", "GetNodeOrNull", "GetBusIndex", "ApplyVolume", "SetShaderParameter", "NameToTag",
        "Load", "StartsWith", "EndsWith", "Contains", "WriteLine", "GetManifestResourceStream", "IsActionPressed", "ToString", "SetStylebox", "SetFont", "SetFontSize", "SetColor",
    ];

    public IReadOnlyList<SourceText> Texts => _texts;
    public IReadOnlyList<Slip> Slips => _slips;

    private readonly List<SourceText> _texts = [];
    private readonly List<Slip> _slips = [];

    public static SourceTexts Read(string root)
    {
        var result = new SourceTexts();
        foreach (var folder in new[] { "game/scripts", "src/Sim" })
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var file = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (file.Contains("/obj/") || file.Contains("/bin/") || Silent.Any(file.StartsWith)) continue;
                result.Add(file, File.ReadAllText(path));
            }
        return result;
    }

    public void Add(string file, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        foreach (var node in root.DescendantNodes())
        {
            if (node is not (LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } or InterpolatedStringExpressionSyntax)) continue;
            var expression = (ExpressionSyntax)node;
            if (IsSilent(expression) || IsMark(expression, root)) continue;
            // Texts broken over several lines are one text for the compiler and one for the translator.
            if (Whole(expression) is not { } whole) continue;
            var key = whole.Key.Trim();
            if (!IsText(key) && !(IsAskedFor(expression) && Word().IsMatch(key))) continue;
            var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            _texts.Add(new(key, file, line));
            if (file.StartsWith("game/", StringComparison.Ordinal) && RemedyFor(whole.Node, whole.Key.Contains("{0}")) is { } remedy) _slips.Add(new(file, line, key, remedy));
        }
        if (file.StartsWith("game/", StringComparison.Ordinal)) FindDrawnTexts(file, root);
    }

    /// <summary>A plain text is looked up by the label that shows it. Everything else has to ask for itself.</summary>
    private static string? RemedyFor(ExpressionSyntax text, bool hasGaps)
    {
        if (Asks(text.Parent)) return hasGaps && text is BinaryExpressionSyntax sum && sum.DescendantNodes(node => node is BinaryExpressionSyntax).Any(part => part is LiteralExpressionSyntax) ? "Lücken und + vertragen sich nicht: einen einzigen Text mit $\"…\" daraus machen" : null;
        if (hasGaps) return "Words.Of($\"…\") darum setzen";
        for (var node = (SyntaxNode)text; node.Parent is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax or SwitchExpressionArmSyntax
            or SwitchExpressionSyntax or BinaryExpressionSyntax or InterpolationSyntax; node = node.Parent)
        {
            if (node.Parent is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression }) return "nicht mit + zusammensetzen, sondern mit Words.Of($\"…\")";
            if (node.Parent is ConditionalExpressionSyntax condition && condition.Condition == node) return null;
        }
        return null;
    }

    /// <summary>Whatever stands inside <c>Words.Of(…)</c> is a text, even a single small word.</summary>
    private static bool IsAskedFor(ExpressionSyntax text) =>
        text.AncestorsAndSelf().TakeWhile(node => node is not StatementSyntax and not MemberDeclarationSyntax).Any(node => Asks(node.Parent));

    private static bool Asks(SyntaxNode? parent) => parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
        && call.Expression.ToString() is "Words.Of" or "Words.Later";

    /// <summary>What is drawn letter by letter gets its text from <c>Words.Of</c> somewhere in the same file.</summary>
    private void FindDrawnTexts(string file, SyntaxNode root)
    {
        var calls = root.DescendantNodes().OfType<InvocationExpressionSyntax>().ToList();
        if (calls.Any(call => call.Expression.ToString() == "Words.Of")) return;
        if (calls.FirstOrDefault(call => NameOf(call) == "DrawString") is not { } drawn) return;
        _slips.Add(new(file, drawn.GetLocation().GetLineSpan().StartLinePosition.Line + 1, "DrawString", "den gezeichneten Text vorher durch Words.Of(…) schicken"));
    }

    private static string NameOf(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
        MemberBindingExpressionSyntax member => member.Name.Identifier.Text,
        SimpleNameSyntax name => name.Identifier.Text,
        _ => "",
    };

    /// <summary>The text together with the literals joined to it by +, or null when it is not the first of them.</summary>
    private static (ExpressionSyntax Node, string Key)? Whole(ExpressionSyntax text)
    {
        var top = text;
        while (top.Parent is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } sum && IsConstant(sum)) top = sum;
        var parts = PartsOf(top).ToList();
        if (parts[0] != text) return null;
        var key = new StringBuilder();
        var gaps = 0;
        foreach (var part in parts)
        {
            if (part is LiteralExpressionSyntax literal)
            {
                key.Append(literal.Token.ValueText);
                continue;
            }
            foreach (var content in ((InterpolatedStringExpressionSyntax)part).Contents)
                key.Append(content is InterpolatedStringTextSyntax words ? words.TextToken.ValueText : "{" + gaps++ + "}");
        }
        return (top, key.ToString());

        static bool IsConstant(ExpressionSyntax expression) => PartsOf(expression).All(part =>
            part is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } or InterpolatedStringExpressionSyntax);
        static IEnumerable<ExpressionSyntax> PartsOf(ExpressionSyntax expression) =>
            expression is BinaryExpressionSyntax sum ? PartsOf(sum.Left).Concat(PartsOf(sum.Right)) : [expression];
    }

    private static bool IsSilent(ExpressionSyntax text)
    {
        foreach (var node in text.Ancestors())
        {
            switch (node)
            {
                case AttributeSyntax or ThrowExpressionSyntax or ThrowStatementSyntax:
                case BaseObjectCreationExpressionSyntax creation when creation is ObjectCreationExpressionSyntax { Type: var type } && type.ToString().EndsWith("Exception", StringComparison.Ordinal):
                case IsPatternExpressionSyntax or ConstantPatternSyntax:
                    return true;
                case InvocationExpressionSyntax call when SilentCalls.Contains(NameOf(call)):
                // The missions remember by such words what has happened.
                case InvocationExpressionSyntax note when note.Expression.ToString() == "stage.Note":
                    return true;
                case StatementSyntax or MemberDeclarationSyntax:
                    return false;
            }
        }
        return false;
    }

    /// <summary>A constant that is only handed to silent calls, or the name of an attack in a mission. The player reads neither.</summary>
    private static bool IsMark(ExpressionSyntax text, SyntaxNode root)
    {
        if (text.Ancestors().OfType<VariableDeclarationSyntax>().FirstOrDefault() is not { Parent: FieldDeclarationSyntax field } declaration) return false;
        if (declaration.Type.ToString() == "Assault[]") return true;
        if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || !field.Modifiers.Any(SyntaxKind.PrivateKeyword)) return false;
        var name = text.Ancestors().OfType<VariableDeclaratorSyntax>().First().Identifier.Text;
        var uses = root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(use => use.Identifier.Text == name).ToList();
        return uses.Count > 0 && uses.All(IsSilent);
    }

    /// <summary>Identifiers are written small or without spaces, texts are not.</summary>
    private static bool IsText(string key)
    {
        if (Names.Contains(key) || key.Contains("://") || key.StartsWith('#') || key.StartsWith("--", StringComparison.Ordinal)) return false;
        var words = Gap().Replace(key, " ");
        if (!Word().IsMatch(words)) return false;
        return key.Contains(' ') || key.Any(c => c > 127 && char.IsLetter(c)) || char.IsUpper(words.TrimStart(' ', ',', '.', ':', '„', '(')[0]);
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Gap();

    [GeneratedRegex(@"\p{L}{2,}")]
    private static partial Regex Word();
}
