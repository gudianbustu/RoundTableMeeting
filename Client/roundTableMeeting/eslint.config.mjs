import parser from '@typescript-eslint/parser'
import oneExportedComponent from './scripts/eslint-one-exported-component.mjs'

export default [
  { ignores: ['src/api/generated/**', 'dist/**', '.cache/**', 'coverage/**', 'playwright-report/**', 'test-results/**'] },
  {
    files: ['**/*.tsx'],
    languageOptions: {
      parser,
      parserOptions: { project: './tsconfig.eslint.json', tsconfigRootDir: import.meta.dirname },
    },
    plugins: { roundtable: { rules: { 'one-exported-component': oneExportedComponent } } },
    rules: { 'roundtable/one-exported-component': 'error' },
  },
]
