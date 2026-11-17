import AxeBuilder from '@axe-core/playwright'

// WCAG 2.0/2.1 A and AA checks at real journey milestones, in both languages.
export async function auditAccessibility(page, stage) {
  const results = await new AxeBuilder({ page })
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
    throw new Error('Accessibility violations in ' + stage + ': ' + report.map((r) => r.id).join(', '))
  }
  console.log('Accessibility audit passed:', stage, '(', results.passes.length, 'checks)')
}
