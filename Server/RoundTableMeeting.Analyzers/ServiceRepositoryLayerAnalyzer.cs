using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RoundTableMeeting.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServiceRepositoryLayerAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor ServiceInRepository = new(
        "RTM0005", "仓储项目禁止服务实现", "服务实现“{0}”应放在 RoundTableMeeting.Application 项目中",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor RepositoryInApplication = new(
        "RTM0006", "Application 项目禁止仓储实现", "仓储实现“{0}”应放在 RoundTableMeeting.Repository.* 项目中",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(ServiceInRepository, RepositoryInApplication);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (options.TryGetValue("build_property.IsTestProject", out var value)
                && bool.TryParse(value, out var isTest) && isTest) return;

            var project = start.Compilation.AssemblyName;
            if (project == "RoundTableMeeting.Application")
                Check("Repository", "RoundTableMeeting.Domain.Repositories", RepositoryInApplication);
            else if (project?.StartsWith("RoundTableMeeting.Repository.", StringComparison.Ordinal) == true)
                Check("Service", "RoundTableMeeting.Abstraction.Services", ServiceInRepository);

            void Check(string suffix, string contractNamespace, DiagnosticDescriptor rule)
            {
                start.RegisterSymbolAction(symbolContext =>
                {
                    var type = (INamedTypeSymbol)symbolContext.Symbol;
                    if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || type.IsImplicitlyDeclared) return;

                    // 具体服务可以直接注册自身；改名的实现也应按其继承的业务契约检查。
                    var matches = type.Name.EndsWith(suffix, StringComparison.Ordinal)
                        || type.Name.EndsWith(suffix + "Impl", StringComparison.Ordinal)
                        || type.AllInterfaces.Any(i => i.Name.EndsWith(suffix, StringComparison.Ordinal)
                            && IsInNamespace(i, contractNamespace));
                    if (matches)
                        symbolContext.ReportDiagnostic(Diagnostic.Create(rule, type.Locations.First(l => l.IsInSource),
                            type.Name));
                }, SymbolKind.NamedType);
            }
        });
    }

    private static bool IsInNamespace(INamedTypeSymbol type, string root)
    {
        var name = type.ContainingNamespace.ToDisplayString();
        return name == root || name.StartsWith(root + ".", StringComparison.Ordinal);
    }
}
