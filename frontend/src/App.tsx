import { ArrowLeft } from 'lucide-react'
import { Route, Routes } from 'react-router-dom'
import { AgentPanel, TopBar } from './components/Shell'
import { renderScreen, screenRoutes } from './features/mortgage-flow/screenRenderer'
import { STEPPER, useMortgageJourney } from './features/mortgage-flow/useMortgageJourney'
import { getApiToken } from './lib/api'

export default function App() {
  const {
    screen,
    locale,
    setLocale,
    app,
    docs,
    set,
    setDocs,
    setChosen,
    setScreen,
    back,
    showBack,
    ask,
    say,
    agent,
    progress,
    messages,
    setAppState,
    resetJourney,
    hasJourney,
  } = useMortgageJourney()

  const body = renderScreen({
    screen,
    locale,
    app,
    docs,
    set,
    setDocs,
    setChosen,
    setScreen,
    setAppState,
    say,
    resetJourney,
    hasJourney,
  })

  const toggleLanguage = () => {
    const scrollY = window.scrollY
    setLocale((current) => (current === 'et' ? 'en' : 'et'))
    window.requestAnimationFrame(() => window.scrollTo({ top: scrollY, left: window.scrollX, behavior: 'auto' }))
  }

  return (
    <div className="min-h-screen bg-[radial-gradient(circle_at_top,_#f4f9f6_0%,_#eef3f1_30%,_#f5f2ee_100%)] text-ink">
      <a href="#main-content" className="sr-only fixed left-4 top-2 z-[100] rounded-xl bg-white px-4 py-2 font-semibold text-accent-deep focus:not-sr-only">
        {locale === 'et' ? 'Liigu põhisisu juurde' : 'Skip to main content'}
      </a>
      <TopBar
        locale={locale}
        onToggleLanguage={toggleLanguage}
        onHome={() => setScreen('landing')}
        step={STEPPER[screen]}
        name={screen !== 'landing' && getApiToken() ? app.nimi || undefined : undefined}
        progress={progress}
      />

      <div className="mx-auto flex max-w-[1400px] gap-6 px-3 pb-8 pt-4 sm:px-6 lg:px-8">
        <main id="main-content" tabIndex={-1} className="min-w-0 flex-1">
          {showBack && (
            <div className="px-4 pt-6 sm:px-8">
              <button onClick={back} className="inline-flex items-center gap-1.5 rounded-full py-1.5 pr-3 pl-2 text-sm text-muted transition hover:bg-black/5 hover:text-ink">
                <ArrowLeft size={16} /> {locale === 'et' ? 'Tagasi' : 'Back'}
              </button>
            </div>
          )}

          <Routes>
            {screenRoutes.map((route) => (
              <Route key={route} path={route} element={body} />
            ))}
            <Route path="*" element={body} />
          </Routes>
        </main>

        {screen !== 'intake' && screen !== 'landing' && screen !== 'login' && <AgentPanel locale={locale} agent={agent} messages={messages} onAsk={ask} />}
      </div>
    </div>
  )
}
