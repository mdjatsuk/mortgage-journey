import type { Dispatch, ReactNode, SetStateAction } from 'react'
import type { Doc } from '../../data'
import type { EuriborState } from '../../lib/loan'
import { FinalApplication } from '../../screens/FinalApplication'
import { Intake } from '../../screens/Intake'
import { Landing, Login } from '../../screens/Start'
import type { Screen } from './useMortgageJourney'
import { api, createAuthenticatedApplication, displayBankName, getApiToken, offerPassesChecks } from '../../lib/api'

export type ScreenRenderProps = {
  screen: Screen
  locale: 'et' | 'en'
  app: any
  docs: any[]
  set: (patch: Partial<any>) => void
  setDocs: Dispatch<SetStateAction<Doc[]>>
  setBanks: (value: any[]) => void
  setChosen: (value: any) => void
  setScreen: (value: Screen) => void
  setAppState: (value: any) => void
  ask: (value: string) => void
  say: (agent: any, text: string, delay?: number) => void
  loading: boolean
  chosenOffer?: any
  banks: any[]
  stream: any
  euribor: EuriborState
  messages: any[]
  resetJourney: () => void
  hasJourney: boolean
}

export const screenRoutes = ['/', '/start', '/landing', '/login', '/intake', '/review', '/status', '/offers', '/decision', '/application'] as const

export function renderScreen(props: ScreenRenderProps): ReactNode {
  const {
    screen,
    locale,
    app,
    docs,
    set,
    setDocs,
    setBanks,
    setChosen,
    setScreen,
    setAppState,
    ask,
    say,
    loading,
    banks,
    stream,
    euribor,
    resetJourney,
    hasJourney,
  } = props

  switch (screen) {
    case 'landing':
      return <Landing locale={locale} hasJourney={hasJourney} onNewJourney={resetJourney}
        onStart={(message) => {
          if (message) sessionStorage.setItem('kl.startMessage', message)
          setScreen('intake')
        }} />
    case 'intake':
      return (
        <Intake
          locale={locale}
          app={app}
          set={set}
          euribor={euribor}
          docs={docs}
          setDocs={setDocs}
          onChoose={async (bank: any) => {
            const existingId = localStorage.getItem('kl.apiId')
            if (getApiToken() && existingId) {
              try {
                // Regenerate/select from the CURRENT authenticated application,
                // not from stale guest cards. Otherwise the UI bank and the
                // backend selected offer could silently disagree.
                const offers = await api.generateOffers(existingId)
                const selected = offers.find((offer) =>
                  displayBankName(offer.bankName) === bank && offerPassesChecks(offer))
                if (!selected?.id) {
                  say('analysis', locale === 'et'
                    ? 'See näidispakkumine ei sobi enam sinu uuendatud andmetega. Arvuta uued eelpakkumised.'
                    : 'This simulated offer is no longer eligible. Please calculate updated indicative offers.')
                  return
                }
                await api.selectOffer(existingId, selected.id)
                setChosen(bank)
                localStorage.setItem('kl.preferredBank', bank)
                setAppState('ready_to_send')
                setScreen('application')
              } catch {
                say('analysis', locale === 'et'
                  ? 'Uuendatud pakkumist ei õnnestunud valida. Proovi uuesti.'
                  : 'Unable to select the updated offer. Please retry.')
              }
              return
            }
            setChosen(bank)
            localStorage.setItem('kl.preferredBank', bank)
            setAppState('decided')
            setScreen('login')
          }}
          onDocsStage={() => setAppState('collecting_documents')}
          onDone={() => setScreen('login')}
        />
      )
    case 'login':
      return (
        <Login
          locale={locale}
          onDone={async (nimi: string, isikukood: string) => {
            set({ nimi, isikukood })
            try {
              const application = { ...app, nimi, isikukood }
              await createAuthenticatedApplication(application)
              setAppState('ready_to_send')
              setScreen('application')
              say('document', locale === 'et' ? 'Jätka oma isikuandmete ja dokumentidega.' : 'Continue with your personal details and documents.')
            } catch (error) {
              if (error instanceof Error && /SCENARIO_MISSING|preliminary scenario is no longer available/i.test(error.message)) {
                setScreen('intake')
                say('analysis', locale === 'et'
                  ? 'Eelmise eelpakkumise kehtivus on lõppenud. Palun arvuta pakkumised uuesti ja vali pank.'
                  : 'Your preliminary offers have expired. Please recalculate them and select a bank.')
                return
              }
              throw error
            }
          }}
        />
      )
    case 'review':
    case 'status':
    case 'offers':
    case 'decision':
      return <p className="mx-auto max-w-xl px-4 py-16 text-center text-muted">{locale === 'et' ? 'Jätkamiseks ava avaleht.' : 'Return to the home page to continue.'}</p>
    case 'application':
      return <FinalApplication locale={locale} app={app} set={set} docs={docs} setDocs={setDocs} onDocumentMessage={(message) => say('document', message, 300)} onEdit={() => setScreen('intake')} onComplete={() => setAppState('submitted')} />
    default:
      return null
  }
}
