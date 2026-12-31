import { post, type AgentOutcome, type Comparison } from '../api'
import { useAction } from '../data'
import { useI18n } from '../i18n'
import { Button, Notice } from '../ui'

/** Starts the agent. It stops at the draft, so this can never buy anything. */
export function Assistant({ data }: { data: Comparison }) {
  const { t, error, list } = useI18n()
  const { request, messages, agentHasWork } = data
  const run = useAction(() => post<{ outcome: AgentOutcome }>(`/requests/${request.id}/agent`))
  const unclear = messages.filter((m) => m.state === 'NeedsPerson')
  const names = unclear.map((m) => data.rfqs.find((r) => r.id === m.rfqId)?.supplier ?? '')
  // The list is sorted by newest round, so the first row of each supplier is the one that counts.
  const newest = data.rfqs.filter((r, i) => data.rfqs.findIndex((x) => x.supplier === r.supplier) === i)
  // The agent never drafts an unusual price by itself.
  const odd = !agentHasWork && data.offers.some((o) => o.recommended && o.market?.far)
  return (
    <section aria-labelledby="assistant">
      <h2 id="assistant" className="mb-1 text-lg">{t('agent')}</h2>
      <p className="mb-3 max-w-prose text-soft">{t('agentHelp')}</p>
      <div className="grid justify-items-start gap-3">
        {run.error && <Notice>{error(run.error)}</Notice>}
        {!run.isPending && run.data?.outcome === 'Unfinished' && agentHasWork && <Notice tone="warn">{t('agentUnfinished')}</Notice>}
        {unclear.length > 0 && <Notice tone="warn">{t('agentNeedsPerson', { list: list(names) })}</Notice>}
        {agentHasWork
          ? <Button busy={run.isPending} onClick={() => run.mutate(undefined)}>{t(run.isPending ? 'agentWorking' : 'agentRun')}</Button>
          : odd ? <Notice tone="warn">{t('agentOddPrice')}</Notice>
          : unclear.length === 0 && <p role="status">{t(newest.some((r) => !r.hasQuote) ? 'agentWaiting' : 'agentYourTurn')}</p>}
      </div>
    </section>
  )
}
