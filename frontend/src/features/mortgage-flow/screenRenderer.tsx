import type { Dispatch, ReactNode, SetStateAction } from 'react'
import type { Doc } from '../../data'
import { FinalApplication } from '../../screens/FinalApplication'
import { Intake } from '../../screens/Intake'
import { Login } from '../../screens/Start'
import type { Screen } from './useMortgageJourney'
import { api, createAuthenticatedApplication } from '../../lib/api'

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
  banks: any[]
  stream: any
  euribor: { rate: number }
  messages: any[]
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
    chosenOffer,
    banks,
    stream,
    euribor,
  } = props

  switch (screen) {
    case 'landing':
    case 'intake':
      return (
        <Intake
          locale={locale}
          app={app}
          set={set}
          euribor={euribor}
          docs={docs}
          setDocs={setDocs}
          onChoose={(bank: any) => {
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
              const applicationId = await createAuthenticatedApplication(application)
              const offers = await api.generateOffers(applicationId)
              const preferred = localStorage.getItem('kl.preferredBank')
              const selected = offers.find((offer) => offer.bankName === preferred && offer.isEligible)
              if (!selected?.id) throw new Error(locale === 'et' ? 'Valitud pangale ei leitud sobivat pakkumist. Kontrolli andmeid.' : 'No matching offer was found for the selected bank. Please check the details.')
              await api.selectOffer(applicationId, selected.id)
              setAppState('ready_to_send')
              setScreen('application')
              say('document', locale === 'et' ? 'Identiteet kinnitatud. Lisa vajadusel dokumendid ja kontrolli taotlust enne saatmist.' : 'Identity confirmed. Upload documents if needed and review your application before submission.')
            } catch (error) {
              say('analysis', error instanceof Error ? error.message : (locale === 'et' ? 'Taotluse saatmine ebaõnnestus.' : 'Application submission failed.'))
              say('analysis', locale === 'et' ? 'Kontrolli sisestatud andmeid ja proovi uuesti.' : 'Please check the details and try again.')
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
      return <FinalApplication locale={locale} app={app} docs={docs} setDocs={setDocs} onEdit={() => setScreen('intake')} onComplete={() => setAppState('sent_to_banks')} />
    case 'decision':
      return chosenOffer ? <Decision locale={locale} offer={chosenOffer} amount={app.laenusumma} years={app.laenu_tahtaeg_aastates} /> : null
    default:
      return null
  }
}
