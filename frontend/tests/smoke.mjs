import { chromium } from 'playwright'
import assert from 'node:assert/strict'
import { auditAccessibility } from './accessibility.mjs'

const browser = await chromium.launch({ headless: true })
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } })
page.setDefaultTimeout(20_000)
const errors = []
page.on('pageerror', (error) => errors.push(error.message))

async function send(text) {
  const input = page.getByRole('textbox', { name: 'Küsimus assistendile' }).first()
  await input.fill(text)
  await page.getByRole('button', { name: 'Saada', exact: true }).first().click()
  await page.waitForTimeout(1100)
}

try {
  await page.goto('http://localhost:8443/', { waitUntil: 'domcontentloaded' })
  await page.getByRole('heading', { name: 'Leia sobiv kodulaen' }).waitFor()
  await auditAccessibility(page, 'landing-et')
  const widths = await page.evaluate(() => [document.documentElement.scrollWidth, document.documentElement.clientWidth])
  assert.ok(widths[0] <= widths[1] + 2, 'Desktop should not horizontally overflow')
  await page.screenshot({ path: 'smoke-01-home-desktop.png', fullPage: true })
  await page.getByRole('button', { name: 'Alusta vestlust' }).click()
  await page.waitForURL('**/intake')
  await auditAccessibility(page, 'intake-et')

  await send('0')
  await page.getByText('Kinnisvara hind peab olema vähemalt 15 000 €', { exact: false }).first().waitFor()
  await send('Soovin osta korterit Tallinnas, hind 200000 eurot.')
  await page.getByText('Sinu edusammud', { exact: true }).waitFor()
  await page.getByText('Kodu ja laen', { exact: true }).first().waitFor()
  // The canonical property type remains Estonian in the backend, but all
  // visible labels must follow the selected UI language.
  await page.getByRole('button', { name: 'EN', exact: true }).click()
  await page.getByText('Apartment', { exact: true }).first().waitFor()
  await page.getByRole('button', { name: 'ET', exact: true }).click()
  await page.getByText('Korter', { exact: true }).first().waitFor()
  await page.getByRole('progressbar', { name: 'Andmete sisestamise edenemine' }).first().waitFor()
  await send('Sissemakse 40000 eurot.')
  await send('Netopalk 3200 eurot.')
  await send('netosissetulek 3000000')
  await page.getByText('Kuine netosissetulek peab olema suurem kui 0 € ja kuni 100 000 €', { exact: false }).waitFor()
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).igakuine_netosissetulek), 3200)
  await send('Eelmisel aastal oli 3000, nüüd on 3500 brutto.')
  await page.getByText('Brutopalk ja netopalk ei ole sama', { exact: false }).waitFor()
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).igakuine_netosissetulek), 3200)
  await send('Laene pole.')
  await send('Ma ei tea, võib-olla 30 või 25. Mis on parem?')
  await page.getByText('25 aasta puhul on tavaliselt kuumakse suurem', { exact: false }).waitFor()
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).laenu_tahtaeg_aastates), 0)
  await send('25 aastat.')

  await page.getByRole('button', { name: 'Arvuta eelpakkumised' }).first().click()
  await page.getByRole('button', { name: /Vali (Luminor|SEB|Swedbank)/ }).first().waitFor({ timeout: 12000 })
  assert.equal(await page.getByRole('button', { name: /Vali (Luminor|SEB|Swedbank)/ }).count(), 3)
  await auditAccessibility(page, 'offers-et')
  // Educational controls must be present on current simulated offers.
  assert.equal(await page.getByRole('button', { name: 'Selgita Euribori' }).count(), 3)
  assert.equal(await page.getByRole('button', { name: 'Selgita marginaali' }).count(), 3)
  await page.getByRole('button', { name: 'Miks', exact: false }).first().click()
  await page.getByText('Kuidas laen aja jooksul muutub', { exact: true }).waitFor({ timeout: 15_000 })
  await page.getByRole('img', { name: 'Näitlik laenujäägi ja makstud intressi graafik aastate lõikes' }).waitFor()
  await page.screenshot({ path: 'smoke-02-offers-desktop.png', fullPage: true })
  await send('Mis siis kui sissemakse oleks 50000?')
  await page.getByText('Kodulaenu mis-siis-kui analüüs', { exact: true }).waitFor({ timeout: 15000 })
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).omafinantseering), 40000)
  console.log('OFFER_BUTTON_COUNT_AFTER_WHAT_IF', await page.getByRole('button', { name: /Vali (Luminor|SEB|Swedbank)/ }).count())
  await page.getByRole('button', { name: /Vali (Luminor|SEB|Swedbank)/ }).first().click()
  await page.waitForURL('**/login')
  await auditAccessibility(page, 'login-et')
  await page.getByRole('button', { name: 'Tagasi' }).click()
  await page.waitForURL('**/intake')
  await page.getByRole('button', { name: /Vali (Luminor|SEB|Swedbank)/ }).first().click()
  await page.waitForURL('**/login')
  await page.locator('input[inputmode=numeric]').fill('48901010001')
  await page.getByRole('button', { name: 'Jätka', exact: true }).click()

  await page.getByRole('heading', { name: 'Lõpeta laenutaotlus' }).waitFor({ timeout: 30_000 })
  // Short follow-ups about edits should guide the user to correction controls
  // instead of asking a generic, non-actionable clarification.
  await page.getByRole('textbox', { name: 'Küsimus assistendile' }).fill('change it')
  await page.getByRole('button', { name: 'Saada', exact: true }).click()
  await page.getByText('Ava ülal Dokumendid.', { exact: false }).first().waitFor()

  await page.getByLabel('Sünniaeg').fill('1990-01-01')
  await page.getByLabel('Telefon').fill('55555555')
  await page.getByLabel('E-post').fill('mortgage-smoke@example.com')
  // Upload goes to the actual authenticated ASP.NET endpoint, not a local UI timer.
  const upload = page.locator('input[type=file]').first()
  await upload.setInputFiles({
    name: 'employment.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('Employment agreement: Mari Tamm. Monthly salary 3200 EUR. Employer: Example Ltd.'),
  })
  await page.getByText('employment.txt').waitFor({ timeout: 30_000 })
  await page.getByRole('button', { name: 'Salvesta ja jätka' }).click()
  await page.getByText('Andmed salvestatud').waitFor({ timeout: 30_000 })
  await auditAccessibility(page, 'application-et')
  await page.screenshot({ path: 'smoke-03-application-desktop.png', fullPage: true })
  for (const checkbox of await page.getByRole('checkbox').all()) await checkbox.check()
  await page.getByRole('button', { name: 'Kinnita demotaotlus' }).click()
  await page.getByRole('heading', { name: 'Demotaotlus salvestatud' }).waitFor({ timeout: 90_000 })
  await auditAccessibility(page, 'submitted-et')
  await page.screenshot({ path: 'smoke-04-submitted-desktop.png', fullPage: true })

  // Refreshing an application must preserve the final state.
  await page.reload()
  await page.getByRole('heading', { name: 'Demotaotlus salvestatud' }).waitFor()
  await page.goto('http://localhost:8443/')
  await page.getByRole('button', { name: 'Alusta täiesti uut demotaotlust' }).click()
  await page.getByRole('heading', { name: 'Leia sobiv kodulaen' }).waitFor()
  await page.getByRole('button', { name: 'EN', exact: true }).click()
  await page.getByRole('heading', { name: 'Find the right home loan' }).waitFor()
  await auditAccessibility(page, 'landing-en')
  await page.reload()
  await page.getByRole('heading', { name: 'Find the right home loan' }).waitFor()
  await page.getByRole('button', { name: 'Start a conversation' }).click()
  await page.getByText('Hello! Tell me in your own words', { exact: false }).waitFor()
  await page.setViewportSize({ width: 390, height: 844 })
  const mobileWidths = await page.evaluate(() => [document.documentElement.scrollWidth, document.documentElement.clientWidth])
  assert.ok(mobileWidths[0] <= mobileWidths[1] + 2, 'Mobile should not horizontally overflow')
  await page.screenshot({ path: 'smoke-05-home-mobile-en.png', fullPage: true })
  for (const message of [
    "I'd like to buy a house",
    'A house in Tallinn costs 180000 euros.',
    'Down payment 36000 euros.',
    'My net income is 3000 EUR.',
    'No loans.',
    '30 years.',
  ]) {
    await page.getByRole('textbox', { name: 'Question for the assistant' }).first().fill(message)
    await page.getByRole('button', { name: 'Send', exact: true }).first().click()
    await page.waitForTimeout(1000)
  }
  // Educational analysis should work BEFORE generating bank offers or
  // completing personal details, using a clear assumed rather than live rate.
  const educationInput = page.getByRole('textbox', { name: 'Question for the assistant' }).first()
  const educationalApiCheck = await page.evaluate(async () => {
    try {
      const response = await fetch('http://localhost:5044/api/mortgage-education/term-comparison', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ propertyPrice: 180000, downPayment: 36000, terms: [20, 30] }),
      })
      return { status: response.status, text: (await response.text()).slice(0, 500) }
    } catch (error) { return { networkError: String(error) } }
  })
  assert.equal(educationalApiCheck.status, 200,
    'Educational calculations must work before scenario creation: ' + JSON.stringify(educationalApiCheck))
  await educationInput.fill('Can you compare 20 vs 30 years for my loan?')
  await page.getByRole('button', { name: 'Send', exact: true }).first().click()
  await page.waitForTimeout(1300)
  console.log('PRE_OFFER_EDUCATION_DIAGNOSTIC', JSON.stringify(await page.evaluate(() => {
    const app = JSON.parse(localStorage.getItem('kl.app') || '{}')
    const messages = JSON.parse(localStorage.getItem('kl.intakeChat') || '{}').msgs || []
    return { known: app.teada, price: app.kinnisvara_ostu_muugi_hind, deposit: app.omafinantseering,
      scenario: localStorage.getItem('kl.scenarioId'), messages: messages.slice(-3) }
  })))
  await page.getByText('Illustrative term comparison', { exact: true }).waitFor({ timeout: 15_000 })
  await page.getByText('Total interest', { exact: false }).first().waitFor()
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).laenu_tahtaeg_aastates), 30,
    'Educational comparison must never mutate the original term')
  await page.getByRole('button', { name: 'Calculate offers', exact: true }).first().click()
  await page.getByRole('button', { name: /Choose (Luminor|SEB|Swedbank)/ }).first().waitFor({ timeout: 20_000 })
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).laenu_tahtaeg_aastates), 30,
    'A direct 30 years answer must be recorded without a premature what-if')
  const compareInput = page.getByRole('textbox', { name: 'Question for the assistant' }).first()
  await compareInput.fill('I would like to compare 10 years and 30 years')
  await page.getByRole('button', { name: 'Send', exact: true }).first().click()
  await page.waitForTimeout(2500)
  const diagnostic = await page.evaluate(() => {
    const chat = JSON.parse(localStorage.getItem('kl.intakeChat') || '{}')
    const application = JSON.parse(localStorage.getItem('kl.app') || '{}')
    return {
      scenarioLoaded: Boolean(localStorage.getItem('kl.scenarioId')),
      term: application.laenu_tahtaeg_aastates,
      messages: (chat.msgs || []).slice(-5).map((m) => ({ from: m.from, text: m.text, simulated: Boolean(m.guestSim) })),
    }
  })
  console.log('WHATIF_REGRESSION_CONTEXT', JSON.stringify(diagnostic))
  await page.getByText('Mortgage what-if analysis', { exact: true }).waitFor({ timeout: 30_000 })
  await page.getByText('Monthly payment change', { exact: true }).waitFor()
  await page.getByText('Interest cost change', { exact: true }).waitFor()
  await page.getByText('Alternative · 10 years', { exact: true }).waitFor()
  assert.equal(await page.getByText('Alternative · 30 years', { exact: true }).count(), 0,
    'Current 30-year term must not be duplicated as a false alternative')
  await page.getByRole('button', { name: 'Use this alternative' }).waitFor()
  assert.equal(await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app')).laenu_tahtaeg_aastates), 30,
    'The what-if comparison must not mutate the confirmed loan term')
  await auditAccessibility(page, 'offers-en-mobile')
  await page.screenshot({ path: 'smoke-06-mobile-english-offers.png', fullPage: true })

  // Mock the model's strict structured response to test the integration without
  // making CI depend on a paid provider key. Backend validation is tested separately.
  await page.route('**/api/copilot/conversation', async (route) => {
    const message = route.request().postDataJSON()?.message ?? ''
    const correction = message.includes('Actually')
    const response = correction ? {
      intent: 'provide_data', reply: 'I found a change to the home price.',
      requiresConfirmation: true,
      updates: [{ field: 'kinnisvara_ostu_muugi_hind', value: '220000' }],
    } : {
      intent: 'provide_data', reply: 'Please confirm.', requiresConfirmation: true,
      updates: [
        { field: 'kinnisvara_ostu_muugi_hind', value: '210000' },
        { field: 'kinnisvara_tyyp', value: 'Korter' },
        { field: 'asukoht', value: 'Tallinn' },
        { field: 'igakuine_netosissetulek', value: '3300' },
      ],
    }
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(response) })
  })
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.goto('http://localhost:8443/')
  await page.getByRole('button', { name: 'Start a completely new demo application' }).click()
  await page.getByRole('heading', { name: 'Find the right home loan' }).waitFor()
  await page.screenshot({ path: 'smoke-07-modern-welcome.png', fullPage: true })
  await page.getByRole('button', { name: 'Start a conversation' }).click()
  const agentInput = page.getByRole('textbox', { name: 'Question for the assistant' }).first()
  await agentInput.fill('I am buying a Tallinn flat for 210k and earn about 3300 net.')
  await page.getByRole('button', { name: 'Send', exact: true }).first().click()
  await page.waitForFunction(() => {
    const app = JSON.parse(localStorage.getItem('kl.app') || '{}')
    return app.kinnisvara_ostu_muugi_hind === 210000 && app.igakuine_netosissetulek === 3300
  })
  await agentInput.fill('Actually the home price is 220000.')
  await page.getByRole('button', { name: 'Send', exact: true }).first().click()
  await page.getByRole('button', { name: 'Confirm details' }).waitFor()
  const beforeConfirm = await page.evaluate(() => JSON.parse(localStorage.getItem('kl.app') || '{}').kinnisvara_ostu_muugi_hind)
  assert.equal(beforeConfirm, 210000, 'Structured changes must require explicit confirmation')
  await page.screenshot({ path: 'smoke-08-structured-confirmation.png', fullPage: true })
  await page.getByRole('button', { name: 'Confirm details' }).click()
  await page.waitForFunction(() => JSON.parse(localStorage.getItem('kl.app') || '{}').kinnisvara_ostu_muugi_hind === 220000)

  assert.deepEqual(errors, [])
  console.log('Mortgage journey end-to-end smoke test passed.')
} catch (error) {
  console.error('Smoke test failed:', error)
  await page.screenshot({ path: 'smoke-failure.png', fullPage: true }).catch(() => {})
  throw error
} finally {
  await browser.close()
}
