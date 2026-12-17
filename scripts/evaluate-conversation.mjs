// Run against a LOCAL backend with a configured OpenAI provider.
// Usage: node scripts/evaluate-conversation.mjs [http://localhost:5044]
// Synthetic test cases only. Do not use real borrower information.
import { readFile } from 'node:fs/promises'
import { randomUUID } from 'node:crypto'

const base = (process.argv[2] || 'http://localhost:5044').replace(/\/$/, '')
const cases = JSON.parse(await readFile(new URL('./conversation-eval-cases.json', import.meta.url), 'utf8'))
let passed = 0
let failed = 0
for (const item of cases) {
  const response = await fetch(base + '/api/copilot/conversation', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      sessionId: randomUUID(),
      language: item.language,
      message: item.message,
      expectedField: item.expectedField || null,
      currentFields: item.currentFields || {},
    }),
  }).catch(error => ({ ok: false, status: 0, json: async () => ({ code: error.message }) }))
  const result = await response.json().catch(() => ({}))
  if (!response.ok) {
    failed++
    console.log('FAIL', item.id, 'HTTP', response.status, result.code || '')
    continue
  }

  const acceptedIntents = {
    what_if_or_clarify: ['what_if', 'clarify'],
    question_or_clarify: ['question', 'clarify'],
  }[item.intent] || [item.intent]
  const intentPass = acceptedIntents.includes(result.intent)
  const updates = Object.fromEntries((result.updates || []).map(u => [u.field, u.value]))
  const fieldsPass = Object.entries(item.updates || {})
    .every(([field, value]) => updates[field] === value)
  const unexpected = !Object.keys(item.updates || {}).length &&
    (result.updates || []).length > 0
  const confirmationPass = item.confirm === undefined ||
    result.requiresConfirmation === item.confirm
  const ok = intentPass && fieldsPass && !unexpected && confirmationPass
  if (ok) passed++
  else failed++
  console.log(ok ? 'PASS' : 'FAIL', item.id,
    'intent=' + result.intent,
    'updates=' + JSON.stringify(updates),
    'confirmation=' + Boolean(result.requiresConfirmation))
}
console.log('\nSynthetic model evaluation:', passed, 'passed,', failed, 'failed.')
console.log('Review qualitative explanations and follow-ups separately; these tests assess structured behavior only.')
process.exitCode = failed ? 1 : 0
