using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RoundTableMeeting.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SingleTopLevelTypeAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "RTM0001",
        "每个手写 C# 文件最多声明一个顶层类型",
        "文件中已有顶层类型“{0}”，请将“{1}”移至独立文件",
        "Structure",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(AnalyzeFile);
    }

    private static void AnalyzeFile(SyntaxTreeAnalysisContext context)
    {
        var root = context.Tree.GetCompilationUnitRoot(context.CancellationToken);
        string? firstName = null;
        // 只进入命名空间。类型体内的声明属于外层类型，不参与文件计数。
        foreach (var node in root.DescendantNodes(n => n == root || n is BaseNamespaceDeclarationSyntax))
        {
            var identifier = node switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier,
                DelegateDeclarationSyntax callback => callback.Identifier,
                _ => default
            };
            if (identifier.IsMissing || identifier.RawKind == 0) continue;

            if (firstName is null)
                firstName = identifier.ValueText;
            else
                context.ReportDiagnostic(Diagnostic.Create(Rule, identifier.GetLocation(), firstName, identifier.ValueText));
        }
    }
}
