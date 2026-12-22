import { lstatSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { parse, type Declaration, type Expression, type Identifier, type Pattern, type Position,
  type Program, type VariableDeclaration, type VariableDeclarator } from 'acorn'

// 只跟踪能从声明确定的值。工厂调用、动态赋值和解构的结果留给浏览器。
function* bindings(pattern: Pattern): Generator<string> {
  switch (pattern.type) {
    case 'Identifier': yield pattern.name; break
    case 'RestElement': yield* bindings(pattern.argument); break
    case 'AssignmentPattern': yield* bindings(pattern.left); break
    case 'ArrayPattern':
      for (const item of pattern.elements) if (item) yield* bindings(item)
      break
    case 'ObjectPattern':
      for (const item of pattern.properties)
        yield* bindings(item.type === 'RestElement' ? item.argument : item.value)
  }
}

// 对可能重新赋值的绑定保持保守。即使写入在分支或嵌套作用域，也交由浏览器判断。
function mayAssign(module: Program, name: string) {
  const pending: unknown[] = [module.body]
  while (pending.length) {
    const item = pending.pop()
    if (!item || typeof item !== 'object') continue
    if ('type' in item) {
      if ((item.type === 'AssignmentExpression' || item.type === 'ForOfStatement' || item.type === 'ForInStatement') &&
          'left' in item) {
        const left = item.left as Pattern | VariableDeclaration
        if (left.type === 'VariableDeclaration') {
          if (left.kind === 'var' && left.declarations.some(d => Array.from(bindings(d.id)).includes(name))) return true
        } else if (Array.from(bindings(left)).includes(name)) return true
      }
    }
    for (const value of Object.values(item)) if (typeof value === 'object') pending.push(value)
  }
  return false
}

export function checkWebEntry(directory: string, entry: string, required: 'mount' | 'getNotification') {
  function fail(reason: string, position?: Position): never {
    const where = position ? ' 第 ' + position.line + ' 行第 ' + (position.column + 1) + ' 列' : ''
    throw Error('网页入口预检 ' + entry + where + '：' + reason)
  }

  let source: string
  try {
    let path = directory
    const file = join(directory, entry)
    for (const part of entry.split('/')) {
      path = join(path, part)
      const info = lstatSync(path)
      if (path === file ? !info.isFile() || info.nlink !== 1 : !info.isDirectory())
        throw Error()
    }
    source = new TextDecoder('utf-8', { fatal: true }).decode(readFileSync(path))
  } catch {
    return fail('请检查入口是否存在、为普通 UTF-8 文件且路径不含链接。')
  }
  if (source.includes('PRIVATE KEY-----')) fail('成品中不能包含私钥。')

  let module: Program
  try {
    module = parse(source, { ecmaVersion: 'latest', sourceType: 'module', locations: true })
  } catch (error) {
    return fail('ES 模块语法错误。', error instanceof SyntaxError ? (error as SyntaxError & { loc?: Position }).loc : undefined)
  }

  let local: string | undefined
  let reminderAlias: Identifier | undefined
  const values = new Map<string, Expression | Declaration | VariableDeclarator>()
  const mutable = new Set<string>()
  for (const item of module.body) {
    if (item.type === 'ImportDeclaration' || item.type === 'ExportAllDeclaration' ||
        (item.type === 'ExportNamedDeclaration' && item.source))
      fail('单文件入口不能依赖其他模块，请先将依赖打包到入口。', item.loc?.start)

    const named = item.type === 'ExportNamedDeclaration'
    if (named) {
      for (const spec of item.specifiers) {
        const exported = spec.exported
        if ((exported.type === 'Identifier' ? exported.name : exported.value) === required &&
            spec.local.type === 'Identifier') {
          local = spec.local.name
          if (required === 'getNotification' && local !== required) reminderAlias = spec.local
        }
      }
    }
    const decl = named || item.type === 'ExportDefaultDeclaration' ? item.declaration : item
    if (decl?.type === 'VariableDeclaration') {
      for (const variable of decl.declarations) {
        const { id, init } = variable
        if (named) for (const name of bindings(id)) if (name === required) local = name
        if (id.type === 'Identifier') {
          if (decl.kind !== 'const') mutable.add(id.name)
          values.set(id.name, init ?? variable)
        }
      }
    } else if ((decl?.type === 'ClassDeclaration' || decl?.type === 'FunctionDeclaration') && decl.id) {
      if (named && decl.id.name === required) local = required
      values.set(decl.id.name, decl)
      mutable.add(decl.id.name)
    }
  }
  if (!local) return fail(required === 'getNotification'
    ? '缺少具名导出 getNotification。请在模块顶层声明并导出同名函数。'
    : '缺少具名导出 mount。')

  // 提醒 Worker 在模块末尾追加处理器，直接调用本地 getNotification。
  // 别名导出时，仅在内存中替换导出项的本地标识符，让解析器核对模块作用域。
  if (reminderAlias) {
    try {
      parse(source.slice(0, reminderAlias.start) + required + source.slice(reminderAlias.end),
        { ecmaVersion: 'latest', sourceType: 'module' })
    } catch {
      fail('提醒脚本缺少本地 getNotification 绑定，请在模块顶层声明并导出同名函数。', reminderAlias.loc?.start)
    }
    checkCallable(required, '本地绑定')
  }
  checkCallable(local, '具名导出')

  // 原模块已通过语法检查。追加同名声明若发生冲突，说明模块内有遮蔽（含提升的 var）。
  function isGlobalConstant(name: string) {
    if (!['undefined', 'NaN', 'Infinity'].includes(name)) return false
    try {
      parse(source + '\n;const ' + name + ' = 0', { ecmaVersion: 'latest', sourceType: 'module' })
      return true
    } catch {
      return false
    }
  }

  // 沿别名链检查，循环引用和外部状态由实际加载诊断。
  function checkCallable(name: string, kind: string) {
    const seen = new Set<string>()
    let value = values.get(name)
    while (value) {
      if (seen.has(name) || (mutable.has(name) && mayAssign(module, name))) return
      while (value?.type === 'SequenceExpression') value = value.expressions.at(-1)
      if (value?.type !== 'Identifier' || isGlobalConstant(value.name)) break
      seen.add(name)
      name = value.name
      value = values.get(name)
    }
    if ((value?.type === 'FunctionDeclaration' || value?.type === 'FunctionExpression') && value.generator)
      fail(kind + ' ' + required + ' 不能使用生成器函数，请改为普通函数并在调用时执行入口逻辑。', value.loc?.start)
    if (value && ['Identifier', 'VariableDeclarator', 'ClassDeclaration', 'Literal', 'ObjectExpression', 'ArrayExpression', 'ClassExpression',
      'TemplateLiteral', 'UnaryExpression', 'BinaryExpression', 'UpdateExpression'].includes(value.type))
      fail(kind + ' ' + required + ' 必须是可调用的函数，请声明并导出入口函数。', value.loc?.start)
  }
}
