import reactHooks from 'eslint-plugin-react-hooks'
import parser from '@typescript-eslint/parser'
import oneExportedComponent from './scripts/eslint-one-exported-component.mjs'
import requireExportDocs from './scripts/eslint-require-export-docs.mjs'

export default [
  { ignores: ['src/api/generated/**', 'dist/**', '.cache/**', 'coverage/**', 'playwright-report/**', 'test-results/**'] },
  {
    ...reactHooks.configs.flat.recommended,
    files: ['**/*.{ts,tsx,mts,cts,js,jsx,mjs,cjs}'],
  },
  {
    files: ['**/*.{ts,tsx,mts,cts,js,jsx,mjs,cjs}'],
    languageOptions: {
      parser,
      parserOptions: { project: './tsconfig.eslint.json', tsconfigRootDir: import.meta.dirname },
    },
    plugins: {
      roundtable: { rules: { 'one-exported-component': oneExportedComponent, 'require-export-docs': requireExportDocs } },
    },
    rules: { 'roundtable/require-export-docs': 'error' },
  },
  {
    files: ['**/*.tsx'],
    rules: { 'roundtable/one-exported-component': 'error' },
  },
]
