import { ChevronDown } from 'lucide-react'
import { Fragment, useState, type ReactNode } from 'react'
import { post, type Market, type Offer, type PurchaseRequest } from '../api'
import { useAction, useNow } from '../data'
import { useI18n, type Key } from '../i18n'
import { Button, Fact, Notice } from '../ui'
import { Arrival, DeliveryRecord, MarketWarning, SourceMessage } from './shared'

const weights: [Key, 'cost' | 'reliability' | 'delivery', number][] =
  [['scoreCost', 'cost', 60], ['scoreReliability', 'reliability', 25], ['scoreDelivery', 'delivery', 15]]

export function ComparisonTable({ request, offers, market, canPrepare, closed }: { request: PurchaseRequest; offers: Offer[]; market: Market | null; canPrepare: boolean; closed: boolean }) {
  const { t, money, more: plus, day, number, error, list, left } = useI18n()
  const now = useNow()
  const [open, setOpen] = useState<string | null>(null)
  const prepare = useAction((quoteId: string) => post(`/requests/${request.id}/drafts`, { quoteId }), () => window.scrollTo({ top: 0 }))
  // After the order the scores mean nothing: every quote expires sooner or later.
  const scored = closed ? [] : offers.filter((o) => o.score)
  const unscored = closed ? offers : offers.filter((o) => !o.score)

  if (offers.length === 0)
    return <section><h2 className="mb-1 text-lg">{t('compare')}</h2><p className="font-medium">{t('noQuotes')}</p><p className="text-soft">{t('noQuotesHelp')}</p></section>

  const toggle = (id: string) => setOpen(open === id ? null : id)
  const more = (o: Offer) => (
    <Button kind="quiet" className="!px-2" aria-expanded={open === o.quoteId} aria-controls={`offer-${o.quoteId}`} onClick={() => toggle(o.quoteId)}>
      {t('details')}<span className="sr-only"> {o.supplier}</span><ChevronDown aria-hidden className={`size-4 transition-transform duration-150 ${open === o.quoteId ? 'rotate-180' : ''}`} />
    </Button>
  )

  return (
    <section>
      <h2 className="mb-3 text-lg">{t(closed ? 'quotesReceived' : 'compare')}</h2>
      {prepare.error && <div className="mb-3"><Notice>{error(prepare.error)}</Notice></div>}
      {scored.length > 0 && (
        <table className="w-full border-y border-line bg-sheet max-lg:block">
          <thead className="max-lg:sr-only">
            <tr className="border-b border-line text-start text-sm text-soft">
              {(['supplier', 'total', 'arrives', 'record', 'score'] as const).map((k) => <th key={k} scope="col" className="px-3 py-2 text-start font-normal">{t(k)}</th>)}
              <th scope="col"><span className="sr-only">{t('details')}</span></th>
            </tr>
          </thead>
          <tbody className="max-lg:block">
            {scored.map((o) => (
              <Fragment key={o.quoteId}>
                <tr className={`border-line not-first:border-t max-lg:grid max-lg:grid-cols-2 max-lg:gap-x-4 max-lg:gap-y-2 max-lg:p-3 ${o.recommended ? 'bg-marker-wash' : ''}`}>
                  <th scope="row" className="px-3 py-3 text-start align-top font-semibold max-lg:col-span-2 max-lg:p-0">
                    <bdi className={o.recommended ? 'bg-marker box-decoration-clone px-1.5' : ''}>{o.supplier}</bdi>
                    {o.recommended && <span className="block text-sm font-medium max-lg:ms-2 max-lg:inline">{t('recommended')}</span>}
                    <span className={`block text-sm font-normal ${Date.parse(o.terms.validUntil!) - now < 86_400_000 ? 'text-warn' : 'text-soft'}`}>{t('validity')} {left(o.terms.validUntil!, now)}</span>
                  </th>
                  <Cell label={t('total')}>
                    <span className="font-semibold whitespace-nowrap">{money(o.cost!.total)}</span>
                    <span className="block text-sm text-soft">{o.extraCostOverCheapest ? plus(o.extraCostOverCheapest) : t('cheapest')}</span>
                    {o.market?.far && <span className="block text-sm text-warn"><MarketWarning offer={o} /></span>}
                  </Cell>
                  <Cell label={t('arrives')}><span className="whitespace-nowrap">{day(o.terms.deliveryDate!)}</span><span className="block text-sm"><Arrival date={o.terms.deliveryDate!} neededBy={request.neededBy} /></span></Cell>
                  <Cell label={t('record')}><DeliveryRecord record={o.record} /></Cell>
                  <Cell label={t('score')}><span className="whitespace-nowrap"><span className="font-semibold">{number(o.score!.total)}</span><span className="text-sm text-soft"> / 100</span></span></Cell>
                  <td className="px-2 py-1.5 text-end align-top max-lg:col-span-2 max-lg:p-0">
                    <div className="flex items-center justify-end gap-1 whitespace-nowrap max-lg:flex-wrap max-lg:justify-start">
                      {canPrepare && <Button kind={o.recommended ? 'primary' : 'secondary'} busy={prepare.isPending && prepare.variables === o.quoteId} disabled={prepare.isPending} onClick={() => prepare.mutate(o.quoteId)}>{t('prepare')}</Button>}
                      {more(o)}
                    </div>
                  </td>
                </tr>
                {open === o.quoteId && <tr id={`offer-${o.quoteId}`} className="max-lg:block"><td colSpan={6} className="bg-sunk px-3 py-5 max-lg:block sm:px-5"><Details offer={o} market={market} /></td></tr>}
              </Fragment>
            ))}
          </tbody>
        </table>
      )}
      {canPrepare && scored.length > 0 && !closed && <p className="mt-2 text-sm text-soft">{t('prepareHelp')}</p>}
      {unscored.length > 0 && (
        <div className={closed ? '' : 'mt-6'}>
          {!closed && <h3 className="mb-2">{t('cannotCompare')}</h3>}
          <ul className="divide-y divide-line border-y border-line">
            {unscored.map((o) => (
              <li key={o.quoteId}>
                <div className="flex flex-wrap items-center justify-between gap-x-4 px-3 py-2">
                  <p><bdi className="font-medium">{o.supplier}</bdi> <span className="ms-2 text-warn">{closed ? '' : list(o.problems.map((p) => t(p)))}</span></p>
                  {more(o)}
                </div>
                {open === o.quoteId && <div id={`offer-${o.quoteId}`} className="bg-sunk px-3 py-5 sm:px-5"><Details offer={o} market={market} /></div>}
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  )
}

function Cell({ label, children }: { label: string; children: ReactNode }) {
  return <td className="px-3 py-3 align-top max-lg:p-0"><span aria-hidden className="block text-sm text-soft lg:hidden">{label}</span>{children}</td>
}

function Details({ offer, market }: { offer: Offer; market: Market | null }) {
  const { t, number, money, amount, day, moment, percent } = useI18n()
  const { terms, cost, score } = offer
  const missing = <span className="text-warn">{t('notStated')}</span>
  return (
    <div className="grid gap-6 lg:grid-cols-[1.4fr_1fr]">
      <dl className="grid content-start gap-4 sm:grid-cols-2">
        <Fact label={t('price')}>
          {terms.unitPrice === null ? missing : <>{number(terms.unitPrice)} <bdi>{terms.currency ?? ''}</bdi> {terms.priceUnit && t(`per_${terms.priceUnit}`)}</>}
          <span className={`block text-sm ${terms.priceIncludesVat === null ? 'text-warn' : 'text-soft'}`}>{t(terms.priceIncludesVat === null ? 'vatUnknown' : terms.priceIncludesVat ? 'priceWithVat' : 'priceWithoutVat')}</span>
        </Fact>
        <Fact label={t('offeredQuantity')}>{terms.quantity === null ? missing : terms.quantityUnit ? amount(terms.quantity, terms.quantityUnit) : number(terms.quantity)}</Fact>
        <Fact label={t('deliveryCost')}>{terms.deliveryCost === null ? missing : terms.deliveryCost === 0 ? t('free') : <>{number(terms.deliveryCost)} <bdi>{terms.currency ?? ''}</bdi></>}</Fact>
        <Fact label={t('deliveryDate')}>{terms.deliveryDate ? day(terms.deliveryDate) : missing}</Fact>
        <Fact label={t('paymentTerms')}>{terms.paymentTerms ? <bdi>{terms.paymentTerms}</bdi> : missing}</Fact>
        <Fact label={t('validUntil')}>{terms.validUntil ? moment(terms.validUntil) : missing}</Fact>
        {offer.market && market && <Fact label={t('marketCheck', { d: market.days })}>
          {offer.market.difference === 0 ? t('sameAsMarket') : t(offer.market.difference > 0 ? 'priceAbove' : 'priceBelow', { p: percent(Math.abs(offer.market.difference)) })}
          <span className="block text-sm text-soft">{t('marketIs', { x: money(market.median), unit: t(`per_${market.unit}`), n: market.quotes, d: market.days })}</span>
        </Fact>}
        {cost && <><Fact label={t('goods')}>{money(cost.goodsBeforeVat)}</Fact><Fact label={t('vat')}>{money(cost.vat)}</Fact></>}
      </dl>
      {offer.source.message !== null && <div className="grid content-start gap-2 lg:order-last lg:col-span-2"><SourceMessage text={offer.source.message} file={offer.source.file} />{offer.source.byAgent && <p className="text-sm text-warn">{t('uncheckedPrice')}</p>}</div>}
      {score && (
        <div>
          <h3 className="mb-2">{t('whyScore')}</h3>
          <dl className="grid gap-2">
            {weights.map(([label, part, weight]) => (
              <div key={part} className="flex justify-between gap-4 border-b border-line pb-2">
                <dt>{t(label)} <span className="text-sm text-soft">({t('weight')} {weight}%)</span></dt>
                <dd>{number(score[part])} <span className="text-sm text-soft">/ 100</span></dd>
              </div>
            ))}
          </dl>
          <p className="mt-2 text-sm text-soft">{t('scoreHelp')}</p>
        </div>
      )}
    </div>
  )
}
