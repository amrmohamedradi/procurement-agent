import { ArrowRight, Check } from 'lucide-react'
import { Link, useParams } from 'react-router'
import type { Comparison, PurchaseRequest, RequestStatus, User } from '../api'
import { useComparison, useRequest } from '../data'
import { useI18n } from '../i18n'
import { Fact, Loaded, Status } from '../ui'
import { Assistant } from './Assistant'
import { ComparisonTable } from './ComparisonTable'
import { DecisionPanel, EarlierDecisions } from './DecisionPanel'
import { History } from './History'
import { DeliveryForm, OrderSummary } from './Order'
import { Suppliers } from './Suppliers'

export function RequestPage({ user }: { user: User }) {
  const { t } = useI18n()
  const id = useParams().id!
  return (
    <>
      <Link to="/" className="mb-3 -ms-1 inline-flex min-h-11 items-center gap-2 px-1 text-soft hover:text-ink">
        <ArrowRight aria-hidden className="size-4 ltr:rotate-180" />{t('back')}
      </Link>
      {user.role === 'SiteEngineer' ? <EngineerView id={id} /> : <BuyerView id={id} user={user} />}
    </>
  )
}

function Title({ request }: { request: PurchaseRequest }) {
  const { t, amount, day, language } = useI18n()
  return (
    <header className="mb-8">
      <div className="flex flex-wrap items-baseline gap-x-4 gap-y-1">
        <h1 className="text-2xl">{amount(request.quantity, request.unit)} {language === 'ar' ? request.materialAr : request.materialEn}</h1>
        <Status value={request.status} />
      </div>
      <dl className="mt-3 flex flex-wrap gap-x-10 gap-y-3">
        <Fact label={t('site')}><bdi>{request.site}</bdi></Fact>
        <Fact label={t('neededBy')}>{day(request.neededBy)}</Fact>
        <Fact label={t('requestedBy')}><bdi>{request.requestedBy}</bdi></Fact>
      </dl>
    </header>
  )
}

function BuyerView({ id, user }: { id: string; user: User }) {
  return <Loaded query={useComparison(id)}>{(data) => <Purchase data={data} user={user} />}</Loaded>
}

function Purchase({ data, user }: { data: Comparison; user: User }) {
  const { request, drafts, offers, rfqs } = data
  const pending = drafts.find((d) => d.decision === null)
  const ordered = drafts.find((d) => d.orderId !== null)
  return (
    <>
      <Title request={request} />
      <div className="grid gap-12">
        {ordered && <OrderSummary draft={ordered} request={request} />}
        {pending && <DecisionPanel key={pending.id} draft={pending} data={data} canDecide={user.role === 'Manager'} />}
        {!pending && !ordered && <Assistant data={data} />}
        {rfqs.length > 0 && <ComparisonTable request={request} offers={offers} market={data.market} canPrepare={!pending && !ordered} closed={!!ordered} />}
        {/* A phone or paper quote can still arrive while the manager is deciding. */}
        <Suppliers data={data} canSend={!pending && !ordered} canRecord={!ordered} />
        <EarlierDecisions drafts={drafts} />
        <History request={request} />
      </div>
    </>
  )
}

const steps: RequestStatus[] = ['New', 'CollectingQuotes', 'AwaitingDecision', 'Ordered', 'Delivered']

/** Site engineers follow progress and record the delivery. The API gives them no prices. */
function EngineerView({ id }: { id: string }) {
  const { t } = useI18n()
  return (
    <Loaded query={useRequest(id)}>{(request) => {
      const at = steps.indexOf(request.status)
      return (
        <>
          <Title request={request} />
          <div className="grid max-w-xl gap-10">
            {request.status === 'Ordered' && <DeliveryForm request={request} />}
            <section>
              <h2 className="mb-3 text-lg">{t('engineerProgress')}</h2>
              <ol className="grid gap-3">
                {steps.slice(1).map((step, index) => {
                  const done = index + 1 < at || request.status === 'Delivered'
                  const current = index + 1 === at && !done
                  return (
                    <li key={step} aria-current={current ? 'step' : undefined} className={`flex items-center gap-3 ${done || current ? '' : 'text-soft'} ${current ? 'font-semibold' : ''}`}>
                      <span aria-hidden className={`grid size-6 place-items-center rounded-full border ${done ? 'border-ink bg-ink text-sheet' : current ? 'border-2 border-ink' : 'border-edge'}`}>{done && <Check className="size-4" />}</span>
                      {t(step)}
                    </li>
                  )
                })}
              </ol>
            </section>
          </div>
        </>
      )
    }}</Loaded>
  )
}
