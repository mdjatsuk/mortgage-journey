import { chromium } from 'playwright'

// Audit-only browser probes: keep observations visible even when they expose
// existing defects. Main branch remains untouched until findings are triaged.
const browser = await chromium.launch({ headless: true })
const page = await browser.newPage({ viewport: { width: 390, height: 844 } })
page.setDefaultTimeout(25_000)
const findings = []
const app = async () => page.evaluate(() => JSON.parse(localStorage.getItem('kl.app') || '{}'))
const messages = async () => page.evaluate(() => JSON.parse(localStorage.getItem('kl.intakeChat') || '{}').msgs || [])
async function send(message) {
  const input = page.getByRole('textbox', { name: 'Question for the assistant' }).first()
  await input.fill(message)
  await page.getByRole('button', { name: 'Send', exact: true }).first().click()
  await page.waitForTimeout(850)
}
try {
  await page.goto('http://localhost:8443/', { waitUntil: 'domcontentloaded' })
  await page.getByRole('button', { name: 'EN', exact: true }).click()
  await page.getByRole('button', { name: 'Start a conversation' }).click()
  await page.waitForURL('**/intake')
  // Exercise the genuine offline-LLM path, which must still obey guest
  // privacy safeguards. No personal data leaves the browser in this probe.
  await page.route('**/api/copilot/conversation', async (route) =>
    route.fulfill({ status: 400, contentType: 'application/json',
      body: JSON.stringify({ code: 'PERSONAL_DATA_IN_GUEST_CHAT',
        message: 'Do not enter national ID or email in guest chat.' }) }))
  await send('My email is qareview@example.invalid')
  const guestEmail = (await app()).email
  const privacyMessages = await messages()
  const warningShown = privacyMessages.some((message) =>
    /Do not enter national ID or email/i.test(message.text || ''))
  findings.push({
    case: 'GUEST_EMAIL_ON_BACKEND_REJECTION',
    expected: 'No guest PII stored and explicit safety warning shown',
    actual: { stored: guestEmail === 'qareview@example.invalid', warningShown },
    verdict: guestEmail === 'qareview@example.invalid' || !warningShown ? 'BUG_REPRODUCED' : 'PASS',
  })
  await page.unroute('**/api/copilot/conversation')
  // Use a deterministic 503 to test the legitimate model-outage fallback.
  await page.route('**/api/copilot/conversation', async (route) =>
    route.fulfill({ status: 503, contentType: 'application/json',
      body: JSON.stringify({ code: 'COPILOT_UNAVAILABLE' }) }))
  await send('for 300k')
  const shortPrice = (await app()).kinnisvara_ostu_muugi_hind
  findings.push({
    case: 'OFFLINE_SHORT_PRICE_REPLY',
    expected: 300000, actual: shortPrice,
    verdict: shortPrice === 300000 ? 'PASS' : 'BUG_REPRODUCED',
  })
  await send('I want to buy a house for 300k')
  await send('I earn net income 5k per month')
  await send('I want 40%')
  const shortDeposit = (await app()).omafinantseering
  findings.push({
    case: 'OFFLINE_SHORT_PERCENT_REPLY',
    expected: 120000, actual: shortDeposit,
    verdict: shortDeposit === 120000 ? 'PASS' : 'BUG_REPRODUCED',
  })
  for (const message of ['Down payment 40%', 'Tallinn', '30 years', 'No loans'])
    await send(message)
  const before = await app()
  findings.push({
    case: 'OFFLINE_FINANCIAL_COLLECTION',
    expected: 'price=300000, house, income=5000, deposit=120000, term=30, no debt',
    actual: {
      price: before.kinnisvara_ostu_muugi_hind,
      type: before.kinnisvara_tyyp,
      income: before.igakuine_netosissetulek,
      deposit: before.omafinantseering,
      term: before.laenu_tahtaeg_aastates,
      debt: before.praegused_laenumaksed,
    },
    verdict: before.kinnisvara_ostu_muugi_hind === 300000 &&
      before.kinnisvara_tyyp === 'Maja' &&
      before.igakuine_netosissetulek === 5000 &&
      before.omafinantseering === 120000 &&
      before.laenu_tahtaeg_aastates === 30 &&
      before.praegused_laenumaksed === 0 ? 'PASS' : 'GAP_REPRODUCED',
  })
  const button = page.getByRole('button', { name: 'Calculate offers', exact: true }).first()
  if (await button.count()) {
    await button.click()
    await page.getByRole('button', { name: /Choose (Luminor|SEB|Swedbank)/ }).first().waitFor({ timeout: 25_000 })
    const id = await page.evaluate(() => localStorage.getItem('kl.scenarioId'))
    findings.push({ case: 'SIMULATION_BASELINE', actual: { idExists: Boolean(id) },
      verdict: id ? 'PASS' : 'GAP_REPRODUCED' })
    await send('Compare 10 and 30 years with net income 5500')
    const after = await app()
    const lastSimulation = (await messages()).slice().reverse().find((message) => message.guestSim)
    const amount = lastSimulation?.guestSim?.inputs?.monthlyNetIncome
    findings.push({
      case: 'MULTI_PARAMETER_WHAT_IF',
      expected: 'Keep 300k house and saved 5k income, simulate 10/30 yrs AND 5.5k income',
      actual: {
        savedTerm: after.laenu_tahtaeg_aastates,
        savedIncome: after.igakuine_netosissetulek,
        simulatedIncome: amount,
        alternativeTerms: (lastSimulation?.guestSim?.alternatives || []).map((x) => x.loanPeriodYears),
      },
      verdict: amount === 5500 && after.igakuine_netosissetulek === 5000
        ? 'PASS' : 'BUG_REPRODUCED',
    })
    // "Compare" must be read-only. Without an explicit "what if" token,
    // the offline fallback may misinterpret comparison terms as confirmed
    // scenario changes, even after offers were calculated.
    await send('Compare property price 350k and term 10 years')
    const afterComparison = await app()
    findings.push({
      case: 'READ_ONLY_COMPARISON_DOES_NOT_COMMIT_NEW_PRICE_OR_TERM',
      expected: { price: 300000, term: 30 },
      actual: {
        price: afterComparison.kinnisvara_ostu_muugi_hind,
        term: afterComparison.laenu_tahtaeg_aastates,
        originalOffersStillAvailable: Boolean(await page.evaluate(() => localStorage.getItem('kl.scenarioId'))),
      },
      verdict: afterComparison.kinnisvara_ostu_muugi_hind === 300000 &&
        afterComparison.laenu_tahtaeg_aastates === 30 ? 'PASS' : 'BUG_REPRODUCED',
    })
  } else findings.push({case:'SIMULATION_BASELINE',verdict:'BLOCKED',actual:'No Calculate offers control'})
  console.log('REVIEW_EDGE_CASE_RESULTS', JSON.stringify(findings, null, 2))
} catch (error) {
  console.error('REVIEW_EDGE_CASE_TEST_ERROR', error)
  console.log('REVIEW_EDGE_CASE_RESULTS', JSON.stringify(findings, null, 2))
  throw error
} finally {
  await browser.close()
}
