import { useState } from 'react'
import { post, type Comparison, type Rfq } from '../api'
import { useAction } from '../data'
import { useI18n } from '../i18n'
import { Button, Notice } from '../ui'
import { labels, QuoteForm } from './QuoteForm'

export function Suppliers({ data, canSend, canRecord }: { data: Comparison; canSend: boolean; canRecord: boolean }) {
  const { t, error, list } = useI18n()
  const { request, rfqs, nextRound } = data
  const [open, setOpen] = useState<string | null>(null)
  const send = useAction((round: number) => post(`/requests/${request.id}/rfqs`, { round }))
  // The API sorts by newest round, so the first row of each supplier is the one that counts.
  const newest = new Map<string, Rfq>()
  for (const rfq of rfqs) if (!newest.has(rfq.supplier)) newest.set(rfq.supplier, rfq)
  const first = rfqs.length === 0

  return (
    <section>
      <h2 className="mb-2 text-lg">{t(first ? 'askSuppliers' : 'suppliersAsked')}</h2>
      {!first && (
        <ul className="mb-4 divide-y divide-line border-y border-line bg-sheet">
          {[...newest.values()].map((rfq) => {
            const message = data.messages.find((m) => m.rfqId === rfq.id && m.state !== 'Quoted')
            return (
            <li key={rfq.id}>
              <div className="grid min-h-15 grid-cols-[1fr_auto] items-center gap-x-4 px-3 py-2 sm:grid-cols-[minmax(0,1fr)_6rem_minmax(8rem,14rem)_14rem] sm:px-4">
                <span className="font-medium"><bdi>{rfq.supplier}</bdi></span>
                <span className="text-sm text-soft">{rfq.isRenewal ? t('renewal') : t('round', { n: rfq.round })}</span>
                <span className={`text-sm ${rfq.hasQuote && !message ? 'text-good' : 'text-warn'}`}>
                  {message ? message.file ? t('fileWaiting') : message.state === 'NeedsPerson' ? message.unclear.length === 0 ? t('messageUnreadable') : t('messageUnclear', { list: list(message.unclear.map((f) => t(labels[f]))) }) : t('messageWaiting') : t(rfq.hasQuote ? 'answered' : 'noAnswer')}</span>
                {canRecord && <Button kind={rfq.hasQuote ? 'quiet' : 'secondary'} className="max-sm:row-start-2 max-sm:col-start-2 max-sm:justify-self-end sm:justify-self-end" aria-expanded={open === rfq.id} onClick={() => setOpen(open === rfq.id ? null : rfq.id)}>
                  {t(rfq.hasQuote ? 'correctQuote' : 'recordQuote')}<span className="sr-only"> {rfq.supplier}</span></Button>}
              </div>
              {open === rfq.id && canRecord && <QuoteForm rfq={rfq} request={request} received={message} onDone={() => setOpen(null)} />}
            </li>
            )
          })}
        </ul>
      )}
      {send.error && <div className="mb-3"><Notice>{error(send.error)}</Notice></div>}
      {canSend && (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
          <Button kind={first ? 'primary' : 'secondary'} busy={send.isPending} onClick={() => send.mutate(nextRound)}>{t(first ? 'askSuppliers' : 'askAgain')}</Button>
          <p className="max-w-prose text-sm text-soft">{t('askSuppliersHelp')}</p>
        </div>
      )}
    </section>
  )
}
