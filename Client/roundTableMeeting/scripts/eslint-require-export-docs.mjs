import ts from 'typescript'

function hasDocumentation(declaration) {
  return ts.getJSDocCommentsAndTags(declaration).some(doc =>
    ts.isJSDoc(doc) && (ts.getTextOfJSDocComment(doc.comment)?.trim() || doc.tags?.length))
}

export default {
  meta: {
    type: 'suggestion',
    schema: [],
    messages: { missing: '请为导出的 {{name}} 添加 /** … */ 文档注释。' },
  },
  create(context) {
    return {
      Program(node) {
        const services = context.sourceCode.parserServices
        const checker = services.program.getTypeChecker()
        const source = services.esTreeNodeToTSNodeMap.get(node)
        const module = checker.getSymbolAtLocation(source)
        if (!module) return

        const checked = new Set()
        for (const exported of checker.getExportsOfModule(module)) {
          const alias = !!(exported.flags & ts.SymbolFlags.Alias)
          if (alias && checker.getTypeOnlyAliasDeclaration(exported)) continue
          const symbol = alias ? checker.getAliasedSymbol(exported) : exported
          const declaration = symbol.valueDeclaration
          // A barrel forwards the original declaration and its documentation.
          if (!declaration || declaration.getSourceFile() !== source || checked.has(symbol)) continue
          checked.add(symbol)
          const type = checker.getTypeOfSymbolAtLocation(symbol, declaration)
          if (!type.getCallSignatures().length && !type.getConstructSignatures().length &&
              !ts.isClassDeclaration(declaration)) continue
          if (symbol.declarations.some(hasDocumentation)) continue

          context.report({
            loc: context.sourceCode.getLocFromIndex((declaration.name || declaration).getStart(source)),
            messageId: 'missing',
            data: { name: declaration.name?.getText(source) || exported.name },
          })
        }
      },
    }
  },
}
