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
    if (!results.violations.length)
      console.log('Accessibility audit passed:', stage, '(', results.passes.length, 'checks)')

    // Static axe checks alone cannot prove the skip link and dialog work via keyboard.
    if (stage === 'landing-et' || stage === 'landing-en') {
      try {
        await auditPage.keyboard.press('Tab')
        const skip = await auditPage.evaluate(() =>
          document.activeElement?.getAttribute('href') === '#main-content')
        if (!skip) throw new Error('Skip link was not first in keyboard order')
        await auditPage.keyboard.press('Enter')
        await auditPage.waitForTimeout(100)
        const atMain = await auditPage.evaluate(() => document.activeElement?.id === 'main-content')
        if (!atMain) throw new Error('Skip link did not move focus to main content')
        console.log('Keyboard skip-link test passed:', stage)
      } catch (error) {
        process.exitCode = 1
        console.error('KEYBOARD_AUDIT_FAILED', stage, error)
      }
    }

    if (stage === 'application-et') {
      try {
        await auditPage.setViewportSize({ width: 390, height: 844 })
        const trigger = auditPage.getByRole('button', { name: 'Näita assistenti' })
        await trigger.click()
        const dialog = auditPage.getByRole('dialog', { name: 'Assistent' })
        await dialog.waitFor()
        // Audit the settled UI, not the 350ms fade-in where opacity
        // temporarily blends text and background into similar grey values.
        await auditPage.waitForTimeout(500)
        const overlay = await new AxeBuilder({ page: auditPage })
          .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
          .analyze()
        if (overlay.violations.length) {
          process.exitCode = 1
          console.error('ACCESSIBILITY_AUDIT_FAILED mobile-assistant-dialog',
            JSON.stringify(overlay.violations.map((v) => ({
              id: v.id, help: v.help,
              nodes: v.nodes.slice(0, 6).map((node) => ({
                target: node.target, summary: node.failureSummary,
              })),
            })), null, 2))
        }
        await auditPage.keyboard.press('Tab')
        const focusInside = await dialog.evaluate((node) => node.contains(document.activeElement))
        if (!focusInside) throw new Error('Tab left the assistant dialog')
        await auditPage.keyboard.press('Escape')
        await dialog.waitFor({ state: 'detached' })
        await auditPage.waitForTimeout(60)
        const restored = await trigger.evaluate((node) => document.activeElement === node)
        if (!restored) throw new Error('Closing the assistant did not restore keyboard focus')
        console.log('Keyboard mobile-dialog test passed')
      } catch (error) {
        process.exitCode = 1
        console.error('KEYBOARD_AUDIT_FAILED mobile-assistant-dialog', error)
      }
    }
  } finally {
    await context.close()
  }
}
