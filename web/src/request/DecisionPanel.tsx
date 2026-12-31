import { useState } from 'react'
import { post, type Comparison, type DecisionKind, type Draft } from '../api'
import { useAction, useNow } from '../data'
import { useI18n } from '../i18n'
import { Button, Fact, Notice } from '../ui'
import { Arrival, DeliveryRecord, focusOnMount, MarketWarning, SourceMessage } from './shared'

const dayInMs = 86_400_000

/** Everything a manager needs to decide in under a minute, in the order they ask for it. */
export function DecisionPanel({ draft, data, canDecide }: { draft: Draft; data: Comparison; canDecide: boolean }) {
  const { t, money, amount, day, moment, left, error, list, language } = useI18n()
  const now = useNow()
  const [asking, setAsking] = useState<DecisionKind | null>(null)
  const [note, setNote] = useState('')
  const decide = useAction((kind: DecisionKind) => post(`/drafts/${draft.id}/decision`, { kind, note: note.trim() || null }))

  const { request, offers } = data
  const offer = offers.find((o) => o.quoteId === draft.quoteId)
  const best = offers.find((o) => o.recommended)
  const remaining = Date.parse(draft.validUntil) - now
  const expired = remaining <= 0
  const problems = offer?.problems ?? []
  // The server checks all of this again. This only avoids offering a button that must fail.
  // An unread file has an empty text, and still counts.
  const newer = offer?.source.newer ?? null
  const canApprove = !!offer && problems.length === 0 && !expired && newer === null
  const extra = offer?.extraCostOverCheapest

  return (
    <section aria-labelledby="decision" className="rounded-lg border border-edge bg-sheet p-4 sm:p-6">
      <h2 id="decision" className="text-lg">{t(canDecide ? 'decide' : 'waitingManager')}</h2>

      <div className="mt-4 grid gap-6 md:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)] md:gap-10">
        <div>
          <p className="text-xl">
            {t('buyFrom')} <strong className={`font-semibold ${offer?.recommended ? 'bg-marker px-1.5' : ''}`}><bdi>{draft.supplier}</bdi></strong>
            {offer?.recommended && <span className="ms-2 text-sm">{t('recommended')}</span>}
          </p>
          <p className="text-soft">{amount(draft.quantity, draft.unit)} {language === 'ar' ? request.materialAr : request.materialEn}</p>
          <p className="mt-5 text-3xl font-semibold">{money(draft.total)}</p>
          <p className="text-soft">
            {list(extra === 0 ? [t('includesVat'), t('cheapest')] : [t('includesVat')])}
          </p>
          {!!extra && <p className="font-medium text-warn">{t('moreThanCheapest', { x: money(extra) })}</p>}
          <dl className="mt-3 grid max-w-xs grid-cols-[1fr_auto] gap-x-6 text-sm">
            <dt className="text-soft">{t('goods')}</dt><dd className="text-end">{money(draft.goodsBeforeVat)}</dd>
            <dt className="text-soft">{t('vat')}</dt><dd className="text-end">{money(draft.vat)}</dd>
            <dt className="text-soft">{t('delivery')}</dt><dd className="text-end">{draft.delivery === 0 ? t('free') : money(draft.delivery)}</dd>
          </dl>
        </div>
        <dl className="grid content-start gap-4 border-line max-md:border-t max-md:pt-5 sm:grid-cols-2 md:grid-cols-1">
          <Fact label={t('arrives')}>{day(draft.deliveryDate)} <Arrival date={draft.deliveryDate} neededBy={request.neededBy} /></Fact>
          {offer && <Fact label={t('record')}><DeliveryRecord record={offer.record} /></Fact>}
          <Fact label={t('payment')}><bdi>{draft.paymentTerms}</bdi></Fact>
          <Fact label={t('validity')}><span title={moment(draft.validUntil)} className={remaining < dayInMs ? 'font-medium text-bad' : ''}>{left(draft.validUntil, now)}</span></Fact>
        </dl>
      </div>

      {offer && offer.source.message !== null && <div className="mt-5"><SourceMessage text={offer.source.message} file={offer.source.file} /></div>}
      {offer && newer !== null && <div className="mt-5"><SourceMessage text={newer} file={offer.source.newerFile} label={t('newMessage')} /></div>}
      <div className="mt-5 grid gap-3 empty:hidden">
        {offer?.source.byAgent && <Notice tone="warn">{t('uncheckedPrice')}</Notice>}
        {!offer ? <Notice>{t('draftStale')}</Notice>
          : problems.length > 0 ? <Notice>{t('draftProblem')} {list(problems.map((p) => t(p)))}</Notice>
          : newer !== null ? <Notice>{t('newerMessage')}</Notice>
          : expired ? <Notice>{t('Expired')}</Notice>
          : remaining < dayInMs && <Notice tone="warn">{t('expiresSoon')}</Notice>}
        {offer?.market?.far && data.market && <Notice tone="warn"><MarketWarning offer={offer} /> {t('marketIs', { x: money(data.market.median), unit: t(`per_${data.market.unit}`), n: data.market.quotes, d: data.market.days })}</Notice>}
        {offer && best && !offer.recommended && <Notice tone="warn">{t('notRecommended', { s: best.supplier })}</Notice>}
        {decide.error && <Notice>{error(decide.error)}</Notice>}
      </div>

      {canDecide && (asking === null ? (
        <div className="mt-6 flex flex-wrap gap-3">
          {canApprove && <Button kind="primary" className="max-sm:w-full" onClick={() => setAsking('Approved')}>{t('approve', { x: money(draft.total) })}</Button>}
          <Button onClick={() => setAsking('AnotherRound')}>{t('anotherRound')}</Button>
          <Button kind="danger" onClick={() => setAsking('Rejected')}>{t('reject')}</Button>
        </div>
      ) : (
        <div ref={focusOnMount} tabIndex={-1} role="group" aria-labelledby="confirm" className="mt-6 grid gap-4 border-t border-line pt-5 outline-none"
          onKeyDown={(e) => { if (e.key === 'Escape' && !decide.isPending) setAsking(null) }}>
          <p id="confirm" className="font-semibold">{asking === 'Approved' ? t('approveAsk') : t(asking === 'Rejected' ? 'reject' : 'anotherRound')}</p>
          <label className="block max-w-xl">
            <span className="mb-1 block font-medium">{t('note')} <span className="text-sm font-normal text-soft">({t('optional')})</span></span>
            <textarea value={note} onChange={(e) => setNote(e.target.value)} dir="auto" rows={2} maxLength={1000} className="control" />
          </label>
          <div className="flex flex-wrap gap-3">
            <Button kind={asking === 'Rejected' ? 'danger' : 'primary'} busy={decide.isPending} disabled={asking === 'Approved' && !canApprove} onClick={() => decide.mutate(asking)}>
              {t(asking === 'Approved' ? 'approveYes' : asking === 'Rejected' ? 'reject' : 'anotherRound')}
            </Button>
            <Button kind="quiet" disabled={decide.isPending} onClick={() => setAsking(null)}>{t('cancel')}</Button>
          </div>
        </div>
      ))}
    </section>
  )
}

export function EarlierDecisions({ drafts }: { drafts: Draft[] }) {
  const { t, money } = useI18n()
  const refused = drafts.filter((d) => d.decision !== null && d.orderId === null)
  if (refused.length === 0) return null
  return (
    <section>
      <h2 className="mb-2 text-lg">{t('earlier')}</h2>
      <ul className="divide-y divide-line border-y border-line">
        {refused.map((d) => (
          <li key={d.id} className="py-3">
            <p><span className="font-medium">{t(d.decision!)}</span>, <bdi>{d.supplier}</bdi>, {money(d.total)}</p>
            <p className="text-soft"><bdi>{d.decidedBy}</bdi>{d.note && <>: <bdi>{d.note}</bdi></>}</p>
          </li>
        ))}
      </ul>
    </section>
  )
}
