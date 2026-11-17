import AxeBuilder from '@axe-core/playwright'

// Run the WCAG A/AA audit in a dedicated browser context. Axe does not
// support pages created by browser.newPage(); the copied session keeps the
// audit isolated without disturbing the existing end-to-end browser journey.
export async function auditAccessibility(page, stage) {
  const browser = page.context().browser()
  if (!browser) throw new Error('Accessibility audit requires a browser')
  const storageState = await page.context().storageState()
  const session = await page.evaluate(() => Object.fromEntries(Object.entries(sessionStorage)))
  const context = await browser.newContext({
    storageState,
    viewport: page.viewportSize() ?? { width: 1440, height: 900 },
  })
  try {
    await context.addInitScript((entries) => {
      for (const [key, value] of Object.entries(entries)) {
        sessionStorage.setItem(key, value)
      }
    }, session)
    const auditPage = await context.newPage()
    await auditPage.goto(page.url(), { waitUntil: 'domcontentloaded' })
    await auditPage.waitForTimeout(250)
    const results = await new AxeBuilder({ page: auditPage })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
      .analyze()
    if (results.violations.length) {
      const report = results.violations.map((violation) => ({
        id: violation.id, impact: violation.impact, description: violation.help,
        nodes: violation.nodes.slice(0, 8).map((node) => ({
          target: node.target, summary: node.failureSummary,
        })),
      }))
      console.error('ACCESSIBILITY_AUDIT_FAILED', stage, JSON.stringify(report, null, 2))
      // Keep testing later screens to report all issues in one CI run, but
      // fail the entire job after the end-to-end browser journey completes.
      process.exitCode = 1
    }
    console.log('Accessibility audit passed:', stage, '(', results.passes.length, 'checks)')
  } finally {
    await context.close()
  }
}
