// Evaluate multi-turn conversational continuity against a locally running backend.
// This does NOT assert that the model's answers are financially correct; human
// reviewers should inspect every transcript. Synthetic financial data only.
// Usage: node scripts/evaluate-dialogue.mjs [http://localhost:5044]
import { randomUUID } from 'node:crypto'

const baseUrl = (process.argv[2] ?? 'http://localhost:5044').replace(/\/$/, '')
const suites = [
  {
    name: 'Uncertain first-time borrower',
    turns: [
      "I'd like a home but I'm not sure what I can afford.",
      "I bring home around three grand each month.",
      "I'm looking somewhere around 220k to 280k.",
      "Can you help me decide what to put down?",
      "I'd like enough money left for emergencies.",
      "What should I think about before choosing the term?",
    ],
  },
  {
    name: 'Changing priorities, short answers and corrections',
    turns: [
      "I'm buying an apartment for €240,000 in Tartu.",
      "My net pay is €4,200.",
      "I can put down €60,000.",
      "I'm mainly worried about monthly payments.",
      "Actually, the apartment might cost €260,000.",
      "What about the total interest if I choose a longer term?",
    ],
  },
  {
    name: 'Estonian exploratory conversation',
    turns: [
      "Soovin osta oma esimest kodu, aga ma ei saa laenudest eriti aru.",
      "Kätte saan umbes 3000 eurot kuus.",
      "Kodu võiks maksta 250 kuni 300 tuhat.",
      "Mis siis kui ma tahan endale ka tagavara jätta?",
      "Kas lühem laen on minu jaoks alati parem?",
    ],
  },
]

let seriousErrors = 0
for (const suite of suites) {
  const sessionId = randomUUID()
  const fields = {}
  let expectedField = null
  let language = suite.name.startsWith('Estonian') ? 'et' : 'en'
  const history = []
  for (const message of suite.turns) {
    const response = await fetch(baseUrl + '/api/copilot/conversation', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ sessionId, language, message, expectedField, currentFields: fields }),
    }).catch(error => ({ ok: false, status: 0, text: async () => error.message }))
    if (!response.ok) {
      history.push({ user: message, error: await response.text() })
      seriousErrors++
      continue
    }
    const outcome = await response.json()
    const updates = outcome.updates ?? []
    if (outcome.intent === 'provide_data' && !outcome.requiresConfirmation) {
      for (const update of updates) {
        if (update.field && typeof update.value === 'string') fields[update.field] = update.value
      }
    }
    const repeatedField = outcome.followUpField && fields[outcome.followUpField]
    if (repeatedField) seriousErrors++
    expectedField = outcome.followUpField ?? null
    history.push({
      user: message,
      reply: outcome.reply,
      followUp: outcome.followUp,
      suggestedReplies: outcome.suggestedReplies,
      updates,
      repeatedField: Boolean(repeatedField),
    })
  }
  console.log('\n' + suite.name + '\n' + JSON.stringify(history, null, 2))
}
console.log('\nPotential structural problems:', seriousErrors)
console.log('Manually assess contextual understanding, supportive tone, nonrepetition, grounded explanations and appropriateness of follow-up choices.')
process.exitCode = seriousErrors ? 1 : 0
