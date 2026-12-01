using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RoundTableMeeting.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServiceContractDirectoryAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "RTM0007", "服务目录只允许声明服务接口",
        "“{0}”位于 Abstraction/Services，此目录只允许声明以 I 开头、以 Service 结尾的服务接口",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.AssemblyName != "RoundTableMeeting.Abstraction") return;
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (!options.TryGetValue("build_property.ProjectDir", out var root) || string.IsNullOrWhiteSpace(root)) return;
            var directory = root.Replace('\\', '/').TrimEnd('/') + "/Services/";
            start.RegisterSyntaxNodeAction(node =>
            {
                if (!node.Node.SyntaxTree.FilePath.Replace('\\', '/').StartsWith(directory, StringComparison.OrdinalIgnoreCase)) return;
                var identifier = node.Node is BaseTypeDeclarationSyntax type
                    ? type.Identifier : ((DelegateDeclarationSyntax)node.Node).Identifier;
                var name = identifier.ValueText;
                if (node.Node is InterfaceDeclarationSyntax && name.Length > "IService".Length
                    && name[0] == 'I' && char.IsUpper(name[1]) && name.EndsWith("Service", StringComparison.Ordinal)) return;

                node.ReportDiagnostic(Diagnostic.Create(Rule, identifier.GetLocation(), name));
            }, SyntaxKind.InterfaceDeclaration, SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration,
                SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.DelegateDeclaration);
        });
    }
}
