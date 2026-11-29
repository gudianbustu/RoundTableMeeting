using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RoundTableMeeting.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SqliteConfigurationDirectoryAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "RTM0004", "SQLite 映射目录只允许声明 EF Core 实体映射类",
        "“{0}”位于 Database/Configurations，仅允许实现 IEntityTypeConfiguration<T> 的映射类。请将业务实体移至 Domain，或将数据库专用记录移至 Database/Models",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.AssemblyName != "RoundTableMeeting.Repository.Sqlite") return;
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (!options.TryGetValue("build_property.ProjectDir", out var projectDir) || string.IsNullOrWhiteSpace(projectDir)) return;
            var directory = projectDir.Replace('\\', '/').TrimEnd('/') + "/Database/Configurations/";
            var contract = start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.IEntityTypeConfiguration`1");
            if (contract is null) return;

            start.RegisterSyntaxNodeAction(node =>
            {
                if (!node.Node.SyntaxTree.FilePath.Replace('\\', '/').StartsWith(directory, StringComparison.OrdinalIgnoreCase)) return;
                if (node.Node.Parent is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)) return;
                if (node.SemanticModel.GetDeclaredSymbol(node.Node, node.CancellationToken) is not INamedTypeSymbol type) return;
                if (type.TypeKind == TypeKind.Class && type.AllInterfaces.Any(i =>
                    SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, contract))) return;

                var identifier = node.Node is BaseTypeDeclarationSyntax declaration
                    ? declaration.Identifier : ((DelegateDeclarationSyntax)node.Node).Identifier;
                node.ReportDiagnostic(Diagnostic.Create(Rule, identifier.GetLocation(), type.Name));
            }, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.StructDeclaration,
                SyntaxKind.RecordStructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.DelegateDeclaration);
        });
    }
}
