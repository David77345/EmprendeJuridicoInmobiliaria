import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import ts from 'typescript'

const source = await readFile(new URL('../src/services/recovery.ts', import.meta.url), 'utf8')
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 } })
const { parseRecoveryTicket } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString('base64')}`)

test('parses the complete local ticket without losing its account-bound reference', () => {
  const reference = '12345678123412341234123456789012'
  const code = 'ABCDEF1234567890ABCDEF1234567890'
  assert.deepEqual(parseRecoveryTicket(` ${reference}.${code} `), { challengeId: '12345678-1234-1234-1234-123456789012', code })
})

test('rejects incomplete or malformed local tickets', () => {
  for (const value of ['', '12345678', 'a.b', '12345678123412341234123456789012.short', '12345678123412341234123456789012.ABCDEF1234567890ABCDEF1234567890.extra'])
    assert.equal(parseRecoveryTicket(value), null)
})
