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
        "RTM0004", "领域实体与数据库映射分层",
        "{0}",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.AssemblyName?.StartsWith("RoundTableMeeting.Repository.", StringComparison.Ordinal) != true) return;
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (options.TryGetValue("build_property.IsTestProject", out var value)
                && bool.TryParse(value, out var isTest) && isTest) return;
            if (!options.TryGetValue("build_property.ProjectDir", out var projectDir) || string.IsNullOrWhiteSpace(projectDir)) return;
            var directory = projectDir.Replace('\\', '/').TrimEnd('/') + "/Database/Configurations/";
            var contract = start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.IEntityTypeConfiguration`1");
            if (contract is null) return;

            var domain = start.Compilation.SourceModule.ReferencedAssemblySymbols
                .FirstOrDefault(assembly => assembly.Name == "RoundTableMeeting.Domain");
            var dbSet = start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbSet`1");
            var dbContext = start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.DbContext");
            var modelBuilder = start.Compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.ModelBuilder");

            // 接口实现使用符号分析，覆盖别名、继承的映射和泛型映射的闭合子类。
            start.RegisterSymbolAction(symbolContext =>
            {
                var type = (INamedTypeSymbol)symbolContext.Symbol;
                foreach (var mapping in type.AllInterfaces.Where(i =>
                    SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, contract)))
                {
                    var entity = mapping.TypeArguments[0];
                    if (OutsideDomain(entity))
                        symbolContext.ReportDiagnostic(EntityDiagnostic(type.Locations.First(l => l.IsInSource), entity));
                }
            }, SymbolKind.NamedType);

            start.RegisterSyntaxNodeAction(node =>
            {
                var name = (GenericNameSyntax)node.Node;
                if (name.TypeArgumentList.Arguments.Count != 1) return;
                var symbol = node.SemanticModel.GetSymbolInfo(name, node.CancellationToken).Symbol;
                var entity = symbol switch
                {
                    INamedTypeSymbol named when SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, dbSet)
                        => named.TypeArguments[0],
                    IMethodSymbol method when method.Name == "Set" && SymbolEqualityComparer.Default.Equals(method.ContainingType, dbContext)
                        || method.Name == "Entity" && SymbolEqualityComparer.Default.Equals(method.ContainingType, modelBuilder)
                        => method.TypeArguments[0],
                    _ => null
                };
                if (entity is not null && OutsideDomain(entity))
                    node.ReportDiagnostic(EntityDiagnostic(name.TypeArgumentList.Arguments[0].GetLocation(), entity));
            }, SyntaxKind.GenericName);

            bool OutsideDomain(ITypeSymbol entity) => entity.TypeKind is not (TypeKind.TypeParameter or TypeKind.Error)
                && !SymbolEqualityComparer.Default.Equals(entity.ContainingAssembly, domain);

            start.RegisterSyntaxNodeAction(node =>
            {
                if (!node.Node.SyntaxTree.FilePath.Replace('\\', '/').StartsWith(directory, StringComparison.OrdinalIgnoreCase)) return;
                if (node.Node.Parent is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)) return;
                if (node.SemanticModel.GetDeclaredSymbol(node.Node, node.CancellationToken) is not INamedTypeSymbol type) return;
                if (type.TypeKind == TypeKind.Class && type.AllInterfaces.Any(i =>
                    SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, contract))) return;

                var identifier = node.Node is BaseTypeDeclarationSyntax declaration
                    ? declaration.Identifier : ((DelegateDeclarationSyntax)node.Node).Identifier;
                node.ReportDiagnostic(Diagnostic.Create(Rule, identifier.GetLocation(),
                    $"“{type.Name}”位于 Database/Configurations，此目录只允许实现 IEntityTypeConfiguration<T> 的映射类"));
            }, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.StructDeclaration,
                SyntaxKind.RecordStructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.DelegateDeclaration);
        });
    }

    private static Diagnostic EntityDiagnostic(Location location, ITypeSymbol entity) =>
        Diagnostic.Create(Rule, location, $"映射实体“{entity.ToDisplayString()}”必须定义在 RoundTableMeeting.Domain，供各数据库仓储共用");
}
