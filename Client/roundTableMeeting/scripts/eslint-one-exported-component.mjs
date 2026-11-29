import ts from 'typescript'

// React's JSX.ElementType includes intrinsic tag strings. Only callable or
// constructable values can be user-defined components.
function reactElementType(program, checker, source) {
  const runtime = ts.resolveModuleName('react/jsx-runtime', source.fileName, program.getCompilerOptions(), ts.sys)
  const declaration = runtime.resolvedModule && program.getSourceFile(runtime.resolvedModule.resolvedFileName)
  const react = declaration && checker.getSymbolAtLocation(declaration)
  const exportedJsx = react && checker.getExportsOfModule(react).find(symbol => symbol.name === 'JSX')
  const jsx = exportedJsx?.flags & ts.SymbolFlags.Alias ? checker.getAliasedSymbol(exportedJsx) : exportedJsx
  const element = jsx && checker.getExportsOfModule(jsx).find(symbol => symbol.name === 'ElementType')
  if (!element) throw new Error('ESLint 无法解析 React.JSX.ElementType，请检查 React 类型依赖。')
  return checker.getDeclaredTypeOfSymbol(element)
}

export default {
  meta: {
    type: 'problem',
    schema: [],
    messages: { extra: '文件已导出组件 {{first}}，请将组件 {{name}} 移至独立文件。' },
  },
  create(context) {
    return {
      Program(node) {
        const services = context.sourceCode.parserServices
        const checker = services.program.getTypeChecker()
        const source = services.esTreeNodeToTSNodeMap.get(node)
        const module = checker.getSymbolAtLocation(source)
        if (!module) return

        const elementType = reactElementType(services.program, checker, source)
        const components = new Map()
        const stars = source.statements.filter(s => ts.isExportDeclaration(s) && !s.exportClause && !s.isTypeOnly)
        for (const exported of checker.getExportsOfModule(module)) {
          const alias = !!(exported.flags & ts.SymbolFlags.Alias)
          if (alias && checker.getTypeOnlyAliasDeclaration(exported)) continue
          const target = alias ? checker.getAliasedSymbol(exported) : exported
          if (!(target.flags & ts.SymbolFlags.Value) || components.has(target)) continue

          const declaration = exported.declarations?.[0]
          const name = exported.name === 'default'
            ? (target.valueDeclaration?.name?.getText() || 'default')
            : exported.name
          if (name !== 'default' && !/^[A-Z]/.test(name)) continue
          const type = checker.getTypeOfSymbolAtLocation(target, source)
          if (!type.getCallSignatures().length && !type.getConstructSignatures().length) continue
          if (!checker.isTypeAssignableTo(type, elementType)) continue

          let location = declaration?.getSourceFile() === source && (declaration.name || declaration)
          if (!location) {
            // For export *, report the local statement that introduced the symbol.
            location = stars.find(s => {
              const imported = checker.getSymbolAtLocation(s.moduleSpecifier)
              return imported && checker.getExportsOfModule(imported).includes(exported)
            })
          }
          if (!location) continue
          components.set(target, { name, position: location.getStart(source) })
        }

        const [first, ...extra] = [...components.values()].sort((a, b) => a.position - b.position)
        for (const component of extra) {
          context.report({
            loc: context.sourceCode.getLocFromIndex(component.position),
            messageId: 'extra',
            data: { first: first.name, name: component.name },
          })
        }
      },
    }
  },
}
