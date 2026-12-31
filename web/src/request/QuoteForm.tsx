import type { SubmitEvent } from 'react'
import { post, type PurchaseRequest, type QuoteTerms, type Rfq, type Unit } from '../api'
import { useAction } from '../data'
import { useI18n } from '../i18n'
import { unitsLike } from '../pages/NewRequestPage'
import { Button, Input, Notice, Select } from '../ui'
import { focusOnMount } from './shared'

/** "Valid until 5 January" means until the end of that day in Cairo, summer time included. */
export function endOfCairoDay(date: string) {
  const noon = new Date(`${date}T12:00:00Z`)
  const name = new Intl.DateTimeFormat('en-US', { timeZone: 'Africa/Cairo', timeZoneName: 'longOffset' })
    .formatToParts(noon).find((p) => p.type === 'timeZoneName')!.value
  return new Date(`${date}T23:59:59${name.replace('GMT', '')}`).toISOString()
}

/** An empty field is sent as null, "not stated". Nothing is filled in for the user. */
function read(form: FormData): QuoteTerms {
  const text = (name: string) => String(form.get(name) ?? '').trim() || null
  const number = (name: string) => { const value = text(name); return value === null ? null : Number(value) }
  const vat = text('vat')
  const validUntil = text('validUntil')
  return {
    unitPrice: number('unitPrice'), currency: text('currency'), priceUnit: text('priceUnit') as Unit | null,
    priceIncludesVat: vat === null ? null : vat === 'yes',
    quantity: number('quantity'), quantityUnit: text('quantityUnit') as Unit | null,
    deliveryCost: number('deliveryCost'), deliveryDate: text('deliveryDate'),
    validUntil: validUntil && endOfCairoDay(validUntil), paymentTerms: text('paymentTerms'),
  }
}

export function QuoteForm({ rfq, request, onDone }: { rfq: Rfq; request: PurchaseRequest; onDone: () => void }) {
  const { t, error } = useI18n()
  const save = useAction((terms: QuoteTerms) => post(`/rfqs/${rfq.id}/quotes`, terms), onDone)
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    save.mutate(read(new FormData(event.currentTarget)))
  }
  const units = unitsLike(request.unit)
  const number = { type: 'number', inputMode: 'decimal', dir: 'ltr', min: 0, step: 0.0001 } as const
  return (
    <form ref={focusOnMount} tabIndex={-1} onSubmit={submit} aria-label={`${t('recordQuote')} ${rfq.supplier}`} className="grid gap-5 bg-sunk p-4 outline-none sm:p-5">
      <p className="font-medium">{t('quoteHelp')}</p>
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Input label={t('unitPrice')} name="unitPrice" {...number} min={0.0001} />
        <Select label={t('priceUnit')} name="priceUnit"><option value="" />{units.map((u) => <option key={u} value={u}>{t(`per_${u}`)}</option>)}</Select>
        <Select label={t('currency')} name="currency"><option value="" />{['EGP', 'USD', 'EUR'].map((c) => <option key={c}>{c}</option>)}</Select>
        <Select label={t('vatQuestion')} name="vat"><option value="" /><option value="yes">{t('yes')}</option><option value="no">{t('no')}</option></Select>
        <Input label={t('quantity')} name="quantity" {...number} min={0.0001} />
        <Select label={t('unit')} name="quantityUnit"><option value="" />{units.map((u) => <option key={u} value={u}>{t(u)}</option>)}</Select>
        <Input label={t('deliveryCost')} name="deliveryCost" help={t('deliveryCostHelp')} {...number} />
        <Input label={t('deliveryDate')} name="deliveryDate" type="date" />
        <Input label={t('validUntil')} name="validUntil" type="date" />
        <div className="sm:col-span-2 lg:col-span-3"><Input label={t('paymentTerms')} name="paymentTerms" dir="auto" maxLength={500} /></div>
      </div>
      {save.error && <Notice>{error(save.error)}</Notice>}
      <div className="flex gap-3"><Button kind="primary" type="submit" busy={save.isPending}>{t('saveQuote')}</Button><Button kind="quiet" onClick={onDone}>{t('cancel')}</Button></div>
    </form>
  )
}
