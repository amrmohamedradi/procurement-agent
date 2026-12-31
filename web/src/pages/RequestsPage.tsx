import { ChevronLeft, Plus } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import type { PurchaseRequest, RequestStatus, Role, User } from '../api'
import { useRequests } from '../data'
import { useI18n } from '../i18n'
import { Button, buttonClass, Loaded, Status } from '../ui'

const waitingFor: Record<Role, RequestStatus[]> = {
  Manager: ['AwaitingDecision'], ProcurementOfficer: ['New', 'CollectingQuotes'], SiteEngineer: ['Ordered'],
}
const shortList = 5

export function RequestsPage({ user }: { user: User }) {
  const { t } = useI18n()
  const requests = useRequests()
  const mine = waitingFor[user.role]
  return (
    <>
      <div className="mb-8 flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl">{t('requests')}</h1>
        <Link to="/requests/new" className={buttonClass('primary')}><Plus aria-hidden className="size-4" />{t('newRequest')}</Link>
      </div>
      <Loaded query={requests}>{(all) => all.length === 0
        ? <div className="max-w-prose"><h2 className="text-lg">{t('noRequests')}</h2><p className="text-soft">{t('noRequestsHelp')}</p></div>
        : <div className="grid gap-10">
            <Group title={t('needsYou')} items={all.filter((r) => mine.includes(r.status))} empty={t('nothingWaiting')} />
            <Group title={t('inProgress')} items={all.filter((r) => !mine.includes(r.status) && r.status !== 'Delivered')} />
            <Group title={t('finished')} items={all.filter((r) => r.status === 'Delivered')} />
          </div>}
      </Loaded>
    </>
  )
}

function Group({ title, items, empty }: { title: string; items: PurchaseRequest[]; empty?: string }) {
  const { t, amount, day, language } = useI18n()
  const [open, setOpen] = useState(false)
  if (items.length === 0 && !empty) return null
  const shown = open ? items : items.slice(0, shortList)
  return (
    <section>
      <h2 className="mb-2 flex items-baseline gap-2 text-lg">{title}<span className="text-sm font-normal text-soft">{items.length}</span></h2>
      {items.length === 0 ? <p className="text-soft">{empty}</p> : (
        <ul className="divide-y divide-line border-y border-line bg-sheet">
          {shown.map((r) => (
            <li key={r.id}>
              <Link to={`/requests/${r.id}`} className="grid min-h-16 grid-cols-[1fr_auto] items-center gap-x-4 px-3 py-3 hover:bg-sunk sm:grid-cols-[minmax(0,2.2fr)_minmax(0,1.6fr)_12rem_10rem_1rem] sm:px-4">
                <span className="font-medium">{amount(r.quantity, r.unit)} {language === 'ar' ? r.materialAr : r.materialEn}</span>
                <span className="col-start-1 truncate text-sm text-soft sm:col-start-auto"><bdi>{r.site}</bdi></span>
                <span className="col-start-1 text-sm text-soft sm:col-start-auto">{t('neededBy')} {day(r.neededBy)}</span>
                <span className="col-start-2 row-start-1 sm:col-start-auto sm:row-start-auto"><Status value={r.status} /></span>
                <ChevronLeft aria-hidden className="hidden size-4 text-soft sm:block ltr:rotate-180" />
              </Link>
            </li>
          ))}
        </ul>
      )}
      {!open && items.length > shortList && <Button kind="quiet" className="mt-1" onClick={() => setOpen(true)}>{t('showAll', { n: items.length })}</Button>}
    </section>
  )
}
