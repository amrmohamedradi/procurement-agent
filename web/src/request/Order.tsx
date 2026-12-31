import type { SubmitEvent } from 'react'
import { post, type Draft, type PurchaseRequest } from '../api'
import { cairoToday, useAction } from '../data'
import { useI18n } from '../i18n'
import { Button, Fact, Input, Notice } from '../ui'
import { Arrival } from './shared'

export function OrderSummary({ draft, request }: { draft: Draft; request: PurchaseRequest }) {
  const { t, money, day, amount } = useI18n()
  return (
    <section>
      <h2 className="mb-3 text-lg">{t('order')}</h2>
      <dl className="mb-6 grid gap-x-8 gap-y-4 border-y border-line bg-sheet p-4 sm:grid-cols-3">
        <Fact label={t('supplier')}><bdi className="font-semibold">{draft.supplier}</bdi></Fact>
        <Fact label={t('total')}><span className="font-semibold">{money(draft.total)}</span></Fact>
        <Fact label={t('quantity')}>{amount(draft.quantity, draft.unit)}</Fact>
        {draft.deliveredOn
          ? <Fact label={t('deliveredOn')}>{day(draft.deliveredOn)}</Fact>
          : <Fact label={t('arrives')}>{day(draft.deliveryDate)} <Arrival date={draft.deliveryDate} neededBy={request.neededBy} /></Fact>}
        <Fact label={t('payment')}><bdi>{draft.paymentTerms}</bdi></Fact>
        <Fact label={t('approvedBy')}><bdi>{draft.decidedBy}</bdi>{draft.note && <span className="block text-soft"><bdi>{draft.note}</bdi></span>}</Fact>
      </dl>
      {!draft.deliveredOn && <DeliveryForm request={request} />}
    </section>
  )
}

export function DeliveryForm({ request }: { request: PurchaseRequest }) {
  const { t, error } = useI18n()
  const save = useAction((deliveredOn: string) => post(`/requests/${request.id}/delivery`, { deliveredOn }))
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    save.mutate(String(new FormData(event.currentTarget).get('deliveredOn')))
  }
  return (
    <form onSubmit={submit} className="grid max-w-md gap-3">
      <Input label={t('deliveredOn')} name="deliveredOn" type="date" max={cairoToday()} help={t('deliveryHelp')} required />
      {save.error && <Notice>{error(save.error)}</Notice>}
      <Button kind="primary" type="submit" busy={save.isPending} className="justify-self-start">{t('recordDelivery')}</Button>
    </form>
  )
}
