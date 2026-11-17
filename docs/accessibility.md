# Accessibility review — mortgage journey demo

## What the automated browser suite checks

The `frontend/tests/smoke.mjs` journey exercises the actual React UI against the
Development ASP.NET API. `frontend/tests/accessibility.mjs` creates an isolated
copy of that browser session for WCAG checks, preserving the original test's
navigation, login and document attachments.

The following milestones are assessed with `@axe-core/playwright`:

| Milestone | Language | Viewport |
|---|---|---|
| Welcome / landing | Estonian | desktop |
| Guest intake | Estonian | desktop |
| Guest offer comparison | Estonian | desktop |
| Simulated Smart-ID login | Estonian | desktop |
| Authenticated application | Estonian | desktop |
| Demo application confirmed | Estonian | desktop |
| Welcome / landing | English | desktop |
| Guest offer comparison | English | mobile |

Axe rules are restricted to `wcag2a`, `wcag2aa`, `wcag21a`, and
`wcag21aa`. A violation logs its rule ID, affected CSS target and failure
summary, and fails CI. Backend unit/integration tests and frontend
TypeScript/Vite builds must also pass.

## Keyboard and focus expectations

1. Use Tab from the start of the page. The **Skip to main content /
   Liigu põhisisu juurde** link must become visible and Enter must focus the
   main content.
2. Navigate the landing form and example prompts only with Tab and Shift+Tab;
   focus must remain visible, buttons must work with Enter, and the form with
   its submit control.
3. Navigate chat messages, proposed changes, simulated offers and explanations;
   the confirmation controls must remain operable without a mouse.
4. Open the simulated Smart-ID stage. The test ID field must have a clear label,
   and progress/error states must not rely on color alone.
5. Upload a *synthetic* TXT or PDF through the keyboard; the target file input
   should be named for the document category. Document conflicts and actions to
   apply a revised salary must be labelled and described in the selected UI
   language.
6. On a narrow viewport, open the assistant overlay. Tab and Shift+Tab must
   remain within the dialog; Escape closes it and returns keyboard focus to the
   invoking control. Screen readers should announce a dialog label.
7. Change the language between Estonian and English. Each visible heading,
   validation issue, simulated-bank condition and document analysis message
   should use the chosen language (except user-authored text or proper names).
8. Enable the OS **reduce motion** setting and repeat navigation. Loading,
   animation and scrolling must not require or enforce motion.
9. At 200% zoom, confirm that controls remain usable and no essential content
   is lost to horizontal clipping. Check a narrow 390px viewport separately.

## Scope and remaining limits

Axe detects many structural, accessible-name and color-contrast issues but
cannot verify meaningful wording, natural-language AI responses, full keyboard
order, real screen-reader speech quality or cognitive accessibility. The items
above are manual acceptance criteria for a human review, not claims that an
assistive-technology laboratory has certified the prototype.

All bank pricing, offers and identity steps in this app are simulations. No
real identification or real personal documents should be used in a demo.
