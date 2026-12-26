import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFile } from 'node:fs/promises'
import ts from 'typescript'

const source = await readFile(new URL('../src/services/api.ts', import.meta.url), 'utf8')
const { outputText } = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 } })
const { api, ApiError, setCsrfToken, money } = await import(`data:text/javascript;base64,${Buffer.from(outputText).toString('base64')}`)

test('shows ASP.NET validation details from application/problem+json', async () => {
  globalThis.fetch = async () => new Response(JSON.stringify({ errors: { request: ['Debe indicar teléfono o correo.'] } }), { status: 400, headers: { 'content-type': 'application/problem+json' } })
  await assert.rejects(api('/api/parties'), error => error instanceof ApiError && error.message === 'Debe indicar teléfono o correo.' && error.status === 400)
})

test('uses the latest CSRF cookie after another tab refreshes the session', async () => {
  setCsrfToken('old-token')
  globalThis.document = { cookie: 'XSRF-TOKEN=latest-token' }
  globalThis.fetch = async (_path, options) => {
    assert.equal(options.headers.get('X-CSRF-TOKEN'), 'latest-token')
    assert.equal(options.credentials, 'same-origin')
    return new Response(null, { status: 204 })
  }
  assert.equal(await api('/api/auth/logout', { method: 'POST' }), undefined)
  delete globalThis.document
})

test('preserves cents in displayed money', () => {
  assert.notEqual(money(10.25), money(10))
  assert.match(money(10.25), /10,25/)
})

test('does not expose an HTML error page as a validation message', async () => {
  globalThis.fetch = async () => new Response('<html>internal server error</html>', { status: 500, headers: { 'content-type': 'text/html' } })
  await assert.rejects(api('/api/contracts'), { message: 'Error HTTP 500' })
})
