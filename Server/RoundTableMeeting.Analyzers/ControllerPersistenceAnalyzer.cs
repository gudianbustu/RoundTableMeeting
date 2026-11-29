using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RoundTableMeeting.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ControllerPersistenceAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "RTM0003", "Controller 应通过服务访问持久化层", "Controller“{0}”直接依赖“{1}”，请通过服务访问仓储或数据库",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var controllerBase = start.Compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ControllerBase");
            if (controllerBase is null) return;

            start.RegisterSyntaxNodeAction(node => Analyze(node, controllerBase),
                SyntaxKind.IdentifierName, SyntaxKind.GenericName, SyntaxKind.ImplicitObjectCreationExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol controllerBase)
    {
        var controller = context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;
        if (!IsController(controller, controllerBase)) return;

        var model = context.SemanticModel;
        var node = context.Node;
        var token = context.CancellationToken;
        var symbol = model.GetSymbolInfo(node, token).Symbol;
        if (symbol is null) return;

        // 显式类型名也覆盖别名、泛型实参、typeof、强制转换和构造函数注入。
        if (symbol is IAliasSymbol alias) symbol = alias.Target;
        var location = node.GetLocation();
        if (node is SimpleNameSyntax name)
        {
            if (name.IsVar) return;
            location = name.Identifier.GetLocation();
        }

        if (symbol is INamedTypeSymbol named)
        {
            if (IsPersistenceType(named)) Report(named);
            return;
        }

        // 普通引用在参数、字段或属性的类型声明处已报告。
        if (symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol)) return;
        var owner = (symbol as IMethodSymbol)?.ReducedFrom?.ContainingType ?? symbol.ContainingType;
        var result = symbol switch
        {
            IMethodSymbol method => method.ReturnType,
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => null
        };
        if (!IsPersistenceType(owner) && !ContainsPersistenceType(result)) return;
        if (symbol is IFieldSymbol or IPropertySymbol && IsController(symbol.ContainingType, controllerBase)) return;

        // GetRequiredService<IRepository>() 的显式类型实参会单独定位。
        if (node is GenericNameSyntax generic && generic.TypeArgumentList.Arguments.Any(arg =>
            ContainsPersistenceType(model.GetTypeInfo(arg, token).Type))) return;

        var receiver = node.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == node => access.Expression,
            MemberBindingExpressionSyntax binding => binding.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault()?.Expression,
            _ => null
        };
        if (receiver is not null)
        {
            var source = model.GetSymbolInfo(receiver, token).Symbol;
            if (source is INamedTypeSymbol type && IsPersistenceType(type)) return;
            if (IsController(source?.ContainingType, controllerBase) && source switch
                {
                    IParameterSymbol p => ContainsPersistenceType(p.Type),
                    IFieldSymbol f => ContainsPersistenceType(f.Type),
                    IPropertySymbol p => ContainsPersistenceType(p.Type),
                    _ => false
                }) return;
        }

        Report(symbol);

        void Report(ISymbol dependency) => context.ReportDiagnostic(Diagnostic.Create(Rule, location,
            controller!.Name, dependency.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)));
    }

    private static bool IsController(INamedTypeSymbol? type, INamedTypeSymbol controllerBase)
    {
        for (; type is not null; type = type.BaseType)
            if (SymbolEqualityComparer.Default.Equals(type, controllerBase)) return true;
        return false;
    }

    private static bool ContainsPersistenceType(ITypeSymbol? type) => type switch
    {
        IArrayTypeSymbol array => ContainsPersistenceType(array.ElementType),
        INamedTypeSymbol named => IsPersistenceType(named) || named.TypeArguments.Any(ContainsPersistenceType),
        _ => false
    };

    private static bool IsPersistenceType(INamedTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            var ns = current.ContainingNamespace.ToDisplayString();
            if (InNamespace(ns, "Microsoft.EntityFrameworkCore") || InNamespace(ns, "Microsoft.Data.Sqlite")
                || InNamespace(ns, "RoundTableMeeting.Repository.Sqlite") || IsRepositoryContract(current)) return true;
        }
        return type?.AllInterfaces.Any(IsRepositoryContract) == true;
    }

    private static bool IsRepositoryContract(INamedTypeSymbol type) =>
        type.TypeKind == TypeKind.Interface && type.Name.EndsWith("Repository", StringComparison.Ordinal)
        && InNamespace(type.ContainingNamespace.ToDisplayString(), "RoundTableMeeting.Domain.Repositories");

    private static bool InNamespace(string name, string root) =>
        name == root || name.StartsWith(root + ".", StringComparison.Ordinal);
}
