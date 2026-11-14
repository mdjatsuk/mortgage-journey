import type { ReactNode } from 'react'
import { BANKS } from '../../data'
import { Decision } from '../../screens/Decision'
import { Intake } from '../../screens/Intake'
import { Offers } from '../../screens/Offers'
import { Review } from '../../screens/Review'
import { Status } from '../../screens/Status'
import { Landing, Login } from '../../screens/Start'
import type { Screen } from './useMortgageJourney'
import { api, createAuthenticatedApplication, setApiToken } from '../../lib/api'

export type ScreenRenderProps = {
  screen: Screen
  locale: 'et' | 'en'
  app: any
  docs: any[]
  set: (patch: Partial<any>) => void
  setDocs: (value: any[]) => void
  setBanks: (value: any[]) => void
  setChosen: (value: any) => void
  setScreen: (value: Screen) => void
  setAppState: (value: any) => void
  ask: (value: string) => void
  say: (agent: any, text: string, delay?: number) => void
  loading: boolean
  chosenOffer: any
  banks: any[]
  stream: any
  euribor: { rate: number }
  messages: any[]
}

export const screenRoutes = ['/', '/start', '/landing', '/login', '/intake', '/review', '/status', '/offers', '/decision'] as const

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
      return (
        <Landing
          locale={locale}
          onStart={() => {
            set({ nimi: '', isikukood: '' })
            setApiToken(null)
            localStorage.removeItem('kl.intakeChat')
            localStorage.removeItem('kl.apiId')
            setScreen('intake')
          }}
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
              const selectedBanks = JSON.parse(localStorage.getItem('kl.pendingBanks') ?? '[]') as string[]
              const offers = await api.generateOffers(applicationId)
              if (!selectedBanks.length || !offers.length) throw new Error(locale === 'et' ? 'Pakkumisi ei saanud laadida.' : 'Offers could not be loaded.')
              localStorage.removeItem('kl.pendingBanks')
              setBanks(selectedBanks)
              setAppState('sent_to_banks')
              setScreen('status')
              say('analysis', locale === 'et' ? 'Taotlus on saadetud valitud pankadele.' : 'The application was sent to the selected banks.')
              stream.start()
            } catch (error) {
              say('analysis', error instanceof Error ? error.message : (locale === 'et' ? 'Taotluse saatmine ebaõnnestus.' : 'Application submission failed.'))
              setScreen('review')
            }
          }}
        />
      )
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
            setBanks([...BANKS])
            stream.finishNow()
            setChosen(bank)
            setAppState('decided')
            setScreen('decision')
          }}
          onDocsStage={() => setAppState((state: any) => (state === 'collecting_info' ? 'collecting_documents' : state))}
          onDone={() => {
            setAppState('ready_to_send')
            setScreen('review')
          }}
        />
      )
    case 'review':
      return (
        <Review
          locale={locale}
          app={app}
          docs={docs}
          onEdit={() => setScreen('intake')}
          onSend={(selectedBanks: string[]) => {
            localStorage.setItem('kl.pendingBanks', JSON.stringify(selectedBanks))
            setScreen('login')
          }}
        />
      )
    case 'status':
      return (
        <Status
          locale={locale}
          banks={banks}
          statuses={stream.statuses}
          events={stream.events}
          onRetry={stream.retry}
          onViewOffers={() => setScreen('offers')}
          onLeave={() =>
            say(
              'analysis',
              locale === 'et'
                ? 'Selge! Saadame sulle teavituse. Kui tagasi tuled, jätkad täpselt siit.'
                : 'Understood! We will notify you. When you return, you can continue exactly from here.',
            )
          }
        />
      )
    case 'offers':
      return (
        <Offers
          locale={locale}
          locale={locale}
          banks={banks}
          statuses={stream.statuses}
          euribor={euribor.rate}
          amount={app.laenusumma}
          years={app.laenu_tahtaeg_aastates}
          loading={loading}
          onAsk={ask}
          onChoose={(offer: any) => {
            setChosen(offer.bank)
            setAppState('decided')
            setScreen('decision')
          }}
        />
      )
    case 'decision':
      return chosenOffer ? <Decision locale={locale} offer={chosenOffer} amount={app.laenusumma} years={app.laenu_tahtaeg_aastates} /> : null
    default:
      return null
  }
}
