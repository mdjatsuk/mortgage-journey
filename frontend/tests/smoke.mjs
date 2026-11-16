import { chromium } from 'playwright'
import assert from 'node:assert/strict'

const browser = await chromium.launch({ headless: true })
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } })
page.setDefaultTimeout(20_000)
const errors = []
page.on('pageerror', (error) => errors.push(error.message))
page.on('response', async (response) => { if (response.url().includes('/api/')) console.log('API', response.status(), response.request().method(), response.url(), (response.status() >= 400 ? (await response.text().catch(() => '')).slice(0,700) : '')) })

async function send(text) {
  const input = page.getByRole('textbox', { name: 'Küsimus assistendile' }).first()
  await input.fill(text)
  await page.getByRole('button', { name: 'Saada', exact: true }).first().click()
  await page.waitForTimeout(1100)
}

try {
  await page.goto('http://localhost:8443/', { waitUntil: 'networkidle' })
  await page.getByRole('heading', { name: 'Leia sobiv kodulaen' }).waitFor()
  const widths = await page.evaluate(() => [document.documentElement.scrollWidth, document.documentElement.clientWidth])
  assert.ok(widths[0] <= widths[1] + 2, 'Desktop should not horizontally overflow')
  await page.screenshot({ path: 'smoke-01-home-desktop.png', fullPage: true })

  await send('Soovin osta korterit Tallinnas, hind 200000 eurot.')
  await send('Sissemakse 40000 eurot.')
  await send('Netopalk 3200 eurot.')
  await send('Laene pole.')

  await page.getByRole('button', { name: 'Arvuta eelpakkumised' }).first().click()
  await page.waitForTimeout(1200)
  console.log('BEFORE_OFFERS', (await page.locator('body').innerText()).slice(-3500))
  console.log('STORAGE', await page.evaluate(() => Object.fromEntries(Object.entries(localStorage).filter(([key]) => key.startsWith('kl.')).map(([key,value])=>[key, value.slice(0,120)]))))
  await page.getByRole('button', { name: /Vali Pank [ABC]/ }).first().waitFor({ timeout: 12000 })
  await page.screenshot({ path: 'smoke-02-offers-desktop.png', fullPage: true })
  await page.getByRole('button', { name: /Vali Pank [ABC]/ }).first().click()
  await page.waitForURL('**/login')
  await page.locator('input[inputmode=numeric]').fill('48901010001')
  await page.getByRole('button', { name: 'Jätka', exact: true }).click()

  await page.getByRole('heading', { name: 'Lõpeta laenutaotlus' }).waitFor({ timeout: 30_000 })
  await page.getByLabel('Sünniaeg').fill('1990-01-01')
  await page.getByLabel('Telefon').fill('55555555')
  await page.getByLabel('E-post').fill('mortgage-smoke@example.com')
  await page.getByRole('button', { name: 'Salvesta ja jätka' }).click()
  await page.getByText('Andmed salvestatud').waitFor({ timeout: 30_000 })
  await page.screenshot({ path: 'smoke-03-application-desktop.png', fullPage: true })

  // Upload goes to the actual authenticated ASP.NET endpoint, not a local UI timer.
  const upload = page.locator('input[type=file]').first()
  await upload.setInputFiles({
    name: 'employment.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('Employment agreement: Test User A. Monthly salary 3200 EUR. Employer: Example Ltd.'),
  })
  await page.getByText('employment.txt').waitFor({ timeout: 30_000 })
  await page.getByRole('checkbox').first().check()
  await page.getByRole('button', { name: 'Esita taotlus' }).click()
  await page.getByRole('heading', { name: 'Taotlus esitatud' }).waitFor({ timeout: 90_000 })
  await page.screenshot({ path: 'smoke-04-submitted-desktop.png', fullPage: true })

  // Refreshing localhost intentionally starts an empty new journey.
  await page.reload()
  await page.getByRole('heading', { name: 'Leia sobiv kodulaen' }).waitFor()
  assert.equal(await page.getByText('employment.txt').count(), 0)
  await page.getByRole('button', { name: 'EN', exact: true }).click()
  await page.getByRole('heading', { name: 'Find the right home loan' }).waitFor()
  await page.reload()
  await page.getByText('Hello! Tell me in your own words', { exact: false }).waitFor()
  await page.setViewportSize({ width: 390, height: 844 })
  const mobileWidths = await page.evaluate(() => [document.documentElement.scrollWidth, document.documentElement.clientWidth])
  assert.ok(mobileWidths[0] <= mobileWidths[1] + 2, 'Mobile should not horizontally overflow')
  await page.screenshot({ path: 'smoke-05-home-mobile-en.png', fullPage: true })
  for (const message of [
    'An apartment in Tallinn costs 180000 euros.',
    'Down payment 36000 euros.',
    'My net income is 3000 EUR.',
    'No loans.',
  ]) {
    await page.getByRole('textbox', { name: 'Question for the assistant' }).first().fill(message)
    await page.getByRole('button', { name: 'Send', exact: true }).first().click()
    await page.waitForTimeout(1000)
  }
  await page.getByRole('button', { name: 'Calculate offers', exact: true }).first().click()
  await page.getByRole('button', { name: /Choose Pank [ABC]/ }).first().waitFor({ timeout: 20_000 })
  await page.screenshot({ path: 'smoke-06-mobile-english-offers.png', fullPage: true })

  assert.deepEqual(errors, [])
  console.log('Mortgage journey end-to-end smoke test passed.')
} catch (error) {
  console.error('Smoke test failed:', error)
  await page.screenshot({ path: 'smoke-failure.png', fullPage: true }).catch(() => {})
  throw error
} finally {
  await browser.close()
}
