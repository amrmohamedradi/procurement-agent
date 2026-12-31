import { useQuery } from '@tanstack/react-query'
import { ChevronDown, Download } from 'lucide-react'
import { useState } from 'react'
import { get, type AuditExport, type PurchaseRequest } from '../api'
import { useI18n, type Key } from '../i18n'
import { Button, Loaded } from '../ui'

const known = ['request.created', 'rfq.sent', 'rfq.renewed', 'file.copied', 'file.copy_failed', 'message.received', 'agent.started', 'agent.finished', 'quote.needs_person', 'quote.read', 'quote.read_failed', 'quote.recorded', 'draft.created', 'draft.decided', 'delivery.recorded']

export function History({ request }: { request: PurchaseRequest }) {
  const { t } = useI18n()
  const [open, setOpen] = useState(false)
  return (
    <section>
      <h2 className="text-lg">
        <button type="button" aria-expanded={open} onClick={() => setOpen(!open)} className="flex min-h-11 items-center gap-2 font-semibold">
          {t('history')}<ChevronDown aria-hidden className={`size-4 transition-transform duration-150 ${open ? 'rotate-180' : ''}`} />
        </button>
      </h2>
      {open && <Entries id={request.id} />}
    </section>
  )
}

function Entries({ id }: { id: string }) {
  const { t, moment } = useI18n()
  const audit = useQuery({ queryKey: ['requests', id, 'audit'], queryFn: () => get<AuditExport>(`/requests/${id}/audit`) })
  const describe = (action: string, data: Record<string, unknown>) => {
    if (!known.includes(action)) return action
    const text = (name: string) => String(data[name] ?? '')
    return t(action as Key, { round: text('round'), supplier: text('supplier'), kind: action === 'draft.decided' ? t(text('kind') as Key) : '' })
  }
  const download = (audit: AuditExport) => {
    const link = document.createElement('a')
    link.href = URL.createObjectURL(new Blob([JSON.stringify(audit, null, 2)], { type: 'application/json' }))
    link.download = `mowared-${id}.json`
    link.click()
    URL.revokeObjectURL(link.href)
  }
  return (
    <Loaded query={audit}>{(data) => (
      <>
        <p className="mb-3 text-soft">{t('historyHelp')}</p>
        <ol className="mb-4 grid gap-2">
          {data.entries.map((e, index) => (
            <li key={`${e.entityId}-${index}`} className="grid gap-x-4 sm:grid-cols-[10rem_1fr]">
              <time dateTime={e.occurredAt} className="text-sm text-soft">{moment(e.occurredAt)}</time>
              <span><bdi className="font-medium">{e.actor ?? t(e.actorType === 'Agent' ? 'agent' : 'system')}</bdi>: {describe(e.action, e.data)}</span>
            </li>
          ))}
        </ol>
        <Button onClick={() => download(data)}><Download aria-hidden className="size-4" />{t('download')}</Button>
      </>
    )}</Loaded>
  )
}
