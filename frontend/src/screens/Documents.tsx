import { useRef, useState } from 'react'
import { ArrowRight, CheckCircle2, FileText, Loader2, RefreshCw, UploadCloud } from 'lucide-react'
import { BANKS, DOC_FEEDBACK, type Doc, type DocStatus } from '../data'
import { Button, Card, Chip, cx } from '../components/ui'

const STATUS: Record<DocStatus, { label: string; tone: 'neutral' | 'accent' | 'warn' | 'bad' }> = {
  missing: { label: 'Puudu', tone: 'neutral' },
  checking: { label: 'Kontrollin…', tone: 'warn' },
  uploaded: { label: 'Üles laaditud', tone: 'warn' },
  verified: { label: 'Kontrollitud', tone: 'accent' },
  invalid: { label: 'Ei sobi', tone: 'bad' },
}

export function Documents({ docs, setDocs, onAgent, onNext, loading }: { docs: Doc[]; setDocs: (fn: (d: Doc[]) => Doc[]) => void; onAgent: (text: string) => void; onNext: () => void; loading?: boolean }) {
  const required = docs.filter((d) => !d.optional)
  const done = required.filter((d) => d.status === 'verified').length

  const upload = (doc: Doc, file: File) => {
    const ok = /\.(pdf|jpe?g|png|asice|bdoc)$/i.test(file.name)
    setDocs((ds) => ds.map((d) => (d.id === doc.id ? { ...d, status: 'checking', fileName: file.name, feedback: undefined } : d)))
    onAgent(`Sain faili „${file.name}” – kontrollin, kas see on ${doc.title.toLowerCase()}…`)
    setTimeout(() => {
      setDocs((ds) => ds.map((d) => (d.id === doc.id ? { ...d, status: 'uploaded' } : d)))
      setTimeout(() => {
        const feedback = ok ? DOC_FEEDBACK[doc.id] : 'See fail ei tundu olevat õiget tüüpi. Palun lae üles PDF või pilt.'
        setDocs((ds) => ds.map((d) => (d.id === doc.id ? { ...d, status: ok ? 'verified' : 'invalid', feedback } : d)))
        onAgent(feedback)
      }, 1100)
    }, 900)
  }

  return (
    <div className="mx-auto max-w-4xl px-4 py-8 pb-32 sm:px-8 lg:pb-12">
      <div className="fade-up mb-8 flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="font-display text-4xl">Dokumendid</h1>
          <p className="mt-2 max-w-lg text-lg text-muted">Panime kõigi kolme panga nõuded kokku üheks nimekirjaks. Iga faili laed üles ainult ühe korra.</p>
        </div>
        <div className="text-right">
          <p className="font-display text-3xl tabular-nums">
            {done}/{required.length}
          </p>
          <p className="text-sm text-muted">kohustuslikku kontrollitud</p>
        </div>
      </div>

      {loading ? (
        <div className="space-y-4">
          {[0, 1, 2].map((i) => (
            <div key={i} className="skeleton h-40 rounded-3xl" />
          ))}
          <p className="text-center text-muted">Küsime pankadelt nende dokumendinõudeid…</p>
        </div>
      ) : docs.length === 0 ? (
        <Card className="text-center">
          <CheckCircle2 className="mx-auto text-accent" size={40} />
          <p className="mt-4 font-display text-2xl">Lisadokumente pole vaja</p>
          <p className="mt-2 text-muted">Pangad said kõik vajaliku sinu andmetest.</p>
        </Card>
      ) : (
        <div className="space-y-4">
          {docs.map((d) => (
            <DocCard key={d.id} doc={d} onFile={(f) => upload(d, f)} />
          ))}
        </div>
      )}

      <div className="mt-8 flex justify-end">
        <Button disabled={done < required.length} onClick={onNext}>
          Vaata üle <ArrowRight size={18} />
        </Button>
      </div>
    </div>
  )
}

function DocCard({ doc, onFile }: { doc: Doc; onFile: (f: File) => void }) {
  const [drag, setDrag] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  const s = STATUS[doc.status]
  const all = doc.banks.length === BANKS.length

  return (
    <Card className="fade-up p-5! sm:p-6!">
      <div className="flex flex-wrap items-start gap-4">
        <span className="grid size-12 shrink-0 place-items-center rounded-2xl bg-canvas text-muted">
          <FileText size={22} />
        </span>
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="text-lg font-semibold">{doc.title}</h2>
            <Chip tone={s.tone}>
              {doc.status === 'checking' && <Loader2 size={13} className="animate-spin" />}
              {s.label}
            </Chip>
          </div>
          <p className="text-muted">{doc.description}</p>
          <div className="mt-2 flex flex-wrap items-center gap-2 text-sm">
            {doc.optional ? (
              <span className="font-medium text-muted">Valikuline · lisa, kui sul on</span>
            ) : (
              <>
                <span className={cx('font-medium', all ? 'text-ink' : 'text-[#3f3a73]')}>{all ? `Vajalik ${doc.banks.length}/${BANKS.length} pangale` : `Ainult ${doc.banks.join(', ')}`}</span>
                <span className="flex gap-1">
                  {BANKS.map((b) => (
                    <span key={b} title={b} className={cx('grid size-6 place-items-center rounded-md text-[0.7rem] font-bold', doc.banks.includes(b) ? 'bg-ink text-white' : 'bg-black/5 text-[#b5afa2]')}>
                      {b.slice(-1)}
                    </span>
                  ))}
                </span>
              </>
            )}
          </div>
        </div>
      </div>

      {doc.status === 'missing' || doc.status === 'invalid' ? (
        <div
          onDragOver={(e) => {
            e.preventDefault()
            setDrag(true)
          }}
          onDragLeave={() => setDrag(false)}
          onDrop={(e) => {
            e.preventDefault()
            setDrag(false)
            const f = e.dataTransfer.files[0]
            if (f) onFile(f)
          }}
          onClick={() => input.current?.click()}
          role="button"
          tabIndex={0}
          onKeyDown={(e) => e.key === 'Enter' && input.current?.click()}
          className={cx('mt-5 flex cursor-pointer flex-col items-center justify-center gap-2 rounded-2xl border-2 border-dashed px-4 py-6 text-center transition sm:flex-row sm:gap-3', drag ? 'border-accent bg-accent-soft' : 'border-line hover:border-[#c9c3b5]')}
        >
          <UploadCloud className="text-accent" />
          <span>
            <b>Lohista fail siia</b> <span className="text-muted">või klõpsa valimiseks · PDF, JPG, PNG</span>
          </span>
          <input ref={input} type="file" hidden onChange={(e) => e.target.files?.[0] && onFile(e.target.files[0])} />
        </div>
      ) : (
        <div className="mt-5 flex items-center gap-3 rounded-2xl bg-canvas px-4 py-3 text-[0.95rem]">
          <FileText size={18} className="text-muted" />
          <span className="truncate">{doc.fileName}</span>
          {doc.status === 'verified' && (
            <button onClick={() => input.current?.click()} className="ml-auto flex shrink-0 items-center gap-1 text-sm text-muted hover:text-ink">
              <RefreshCw size={14} /> Asenda
            </button>
          )}
          <input ref={input} type="file" hidden onChange={(e) => e.target.files?.[0] && onFile(e.target.files[0])} />
        </div>
      )}

      {doc.feedback && (
        <p className={cx('fade-up mt-3 flex items-start gap-2 text-[0.95rem]', doc.status === 'invalid' ? 'text-bad' : 'text-accent-deep')}>
          <CheckCircle2 size={18} className="mt-0.5 shrink-0" /> <span><b>Dokumentide assistent:</b> {doc.feedback}</span>
        </p>
      )}
    </Card>
  )
}
