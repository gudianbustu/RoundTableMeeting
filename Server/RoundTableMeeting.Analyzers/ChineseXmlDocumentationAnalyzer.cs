using System.Collections.Immutable;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RoundTableMeeting.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ChineseXmlDocumentationAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new(
        "RTM0002", "提供中文 XML 文档", "“{0}”需要中文 XML 文档：{1}",
        "Documentation", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (options.TryGetValue("build_property.IsTestProject", out var value)
                && bool.TryParse(value, out var isTest) && isTest) return;

            start.RegisterSymbolAction(Analyze, SymbolKind.NamedType, SymbolKind.Method,
                SymbolKind.Property, SymbolKind.Event, SymbolKind.Field);
        });
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var symbol = context.Symbol;
        if (symbol.IsImplicitlyDeclared || symbol.DeclaringSyntaxReferences.IsEmpty) return;
        var syntax = symbol.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken);
        if (!NeedsDocumentation(symbol, syntax)) return;

        var doc = ReadDocumentation(symbol, context.CancellationToken);
        if (doc?.Elements("inheritdoc").Any(tag => CanInherit(tag, symbol, context.Compilation)) == true) return;

        var missing = new List<string>();
        void Require(string tag, string? name = null)
        {
            if (doc?.Elements(tag).Any(element =>
                (name is null || (string?)element.Attribute("name") == name)
                && element.DescendantNodes().OfType<XText>().Any(text => ContainsHan(text.Value))) == true) return;
            missing.Add(name is null ? $"<{tag}>" : $"<{tag} name=\"{name}\">");
        }

        Require("summary");
        if (symbol is INamedTypeSymbol type)
        {
            foreach (var parameter in type.TypeParameters) Require("typeparam", parameter.Name);
            if (type.DelegateInvokeMethod is { } invoke) CheckSignature(invoke);
            else
            {
                // 主构造函数的参数记录在类型上，包括在另一个 partial 文件中声明的参数。
                foreach (var constructor in type.InstanceConstructors)
                    if (constructor.DeclaringSyntaxReferences.Any(reference =>
                        reference.GetSyntax(context.CancellationToken) is TypeDeclarationSyntax))
                        foreach (var parameter in constructor.Parameters) Require("param", parameter.Name);
            }
        }
        else if (symbol is IMethodSymbol method) CheckSignature(method);
        else if (symbol is IPropertySymbol property)
            foreach (var parameter in property.Parameters) Require("param", parameter.Name);

        if (missing.Count > 0)
            context.ReportDiagnostic(Diagnostic.Create(Rule, symbol.Locations.First(location => location.IsInSource),
                symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), string.Join("、", missing)));

        void CheckSignature(IMethodSymbol signature)
        {
            foreach (var parameter in signature.TypeParameters) Require("typeparam", parameter.Name);
            foreach (var parameter in signature.Parameters) Require("param", parameter.Name);
            if (signature.MethodKind is MethodKind.Constructor || signature.ReturnsVoid) return;
            var returns = signature.ReturnType;
            if (SymbolEqualityComparer.Default.Equals(returns, context.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task"))
                || SymbolEqualityComparer.Default.Equals(returns, context.Compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask"))) return;
            Require("returns");
        }
    }

    private static bool NeedsDocumentation(ISymbol symbol, SyntaxNode syntax)
    {
        if (symbol is IMethodSymbol method)
        {
            if (method.AssociatedSymbol is not null || method.MethodKind is MethodKind.Destructor or MethodKind.StaticConstructor
                || syntax is TypeDeclarationSyntax or DelegateDeclarationSyntax) return false;
            if (method.PartialDefinitionPart is not null) return false;
        }
        if (symbol is IPropertySymbol property && (syntax is ParameterSyntax || property.PartialDefinitionPart is not null)) return false;
        for (var outer = symbol.ContainingType; outer is not null; outer = outer.ContainingType)
            if (outer.DeclaredAccessibility == Accessibility.Private || outer.IsImplicitlyDeclared) return false;
        return symbol is INamedTypeSymbol { ContainingType: null }
            || symbol.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected
                or Accessibility.ProtectedOrInternal or Accessibility.ProtectedAndInternal
            || ExplicitImplementations(symbol).Any();
    }

    private static XElement? ReadDocumentation(ISymbol symbol, CancellationToken cancellation)
    {
        var xml = symbol.GetDocumentationCommentXml(cancellationToken: cancellation);
        if (string.IsNullOrWhiteSpace(xml)) return null;
        try { return XElement.Parse(xml); }
        catch (XmlException) { return null; }
    }

    private static IEnumerable<ISymbol> ExplicitImplementations(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => method.ExplicitInterfaceImplementations,
        IPropertySymbol property => property.ExplicitInterfaceImplementations,
        IEventSymbol evt => evt.ExplicitInterfaceImplementations,
        _ => Enumerable.Empty<ISymbol>()
    };

    private static bool CanInherit(XElement tag, ISymbol symbol, Compilation compilation)
    {
        if (tag.Attribute("cref") is { } cref)
        {
            var target = DocumentationCommentId.GetFirstSymbolForDeclarationId(cref.Value, compilation);
            return target is not null && !SymbolEqualityComparer.Default.Equals(target, symbol);
        }
        if (symbol.IsOverride || ExplicitImplementations(symbol).Any()) return true;
        if (symbol is INamedTypeSymbol named)
            return !named.Interfaces.IsEmpty || named is { TypeKind: TypeKind.Class, BaseType.SpecialType: SpecialType.None };
        var owner = symbol.ContainingType;
        return owner is not null && owner.AllInterfaces.Any(contract => contract.GetMembers(symbol.Name).Any(member =>
            SymbolEqualityComparer.Default.Equals(owner.FindImplementationForInterfaceMember(member), symbol)));
    }

    private static bool ContainsHan(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            var scalar = char.ConvertToUtf32(value, index);
            if (scalar is >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF
                or >= 0x20000 and <= 0x2EE5F or >= 0x2F800 and <= 0x2FA1F or >= 0x30000 and <= 0x3347F) return true;
            if (scalar > char.MaxValue) index++;
        }
        return false;
    }
}
