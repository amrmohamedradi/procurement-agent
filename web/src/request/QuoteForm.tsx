import { Paperclip } from 'lucide-react'
import { useRef, useState, type SubmitEvent } from 'react'
import { post, upload, type Message, type PurchaseRequest, type QuoteField, type QuoteTerms, type Reading, type Rfq, type SourceFile, type Unit, type Upload } from '../api'
import { useAction } from '../data'
import { useI18n, type Key } from '../i18n'
import { unitsLike } from '../pages/NewRequestPage'
import { Button, Input, Notice, Select, Textarea } from '../ui'
import { focusOnMount, SourceMessage } from './shared'

/** "Valid until 5 January" means until the end of that day in Cairo, summer time included. */
export function endOfCairoDay(date: string) {
  const noon = new Date(`${date}T12:00:00Z`)
  const name = new Intl.DateTimeFormat('en-US', { timeZone: 'Africa/Cairo', timeZoneName: 'longOffset' })
    .formatToParts(noon).find((p) => p.type === 'timeZoneName')!.value
  return new Date(`${date}T23:59:59${name.replace('GMT', '')}`).toISOString()
}

const cairoDay = (moment: string) => new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Cairo' }).format(new Date(moment))

/** An empty field is sent as null, "not stated". Nothing is filled in for the user. */
function read(form: FormData, found: QuoteTerms | undefined): QuoteTerms {
  const text = (name: string) => String(form.get(name) ?? '').trim() || null
  const number = (name: string) => { const value = text(name); return value === null ? null : Number(value) }
  const vat = text('vat')
  const validUntil = text('validUntil')
  return {
    unitPrice: number('unitPrice'), currency: text('currency'), priceUnit: text('priceUnit') as Unit | null,
    priceIncludesVat: vat === null ? null : vat === 'yes',
    quantity: number('quantity'), quantityUnit: text('quantityUnit') as Unit | null,
    deliveryCost: number('deliveryCost'), deliveryDate: text('deliveryDate'),
    // "Valid 24 hours" ends at an exact time. The form shows only the day, so keep the time unless the day was changed.
    validUntil: validUntil && (found?.validUntil && cairoDay(found.validUntil) === validUntil ? found.validUntil : endOfCairoDay(validUntil)),
    paymentTerms: text('paymentTerms'),
  }
}

export const labels: Record<QuoteField, Key> = {
  unitPrice: 'unitPrice', priceUnit: 'priceUnit', currency: 'currency', priceIncludesVat: 'vatQuestion', quantity: 'quantity', quantityUnit: 'unit',
  deliveryCost: 'deliveryCost', deliveryDate: 'deliveryDate', validUntil: 'validUntil', paymentTerms: 'paymentTerms',
}

const maxBytes = 5 * 1024 * 1024

export function QuoteForm({ rfq, request, received, onDone }: { rfq: Rfq; request: PurchaseRequest; received: Message | undefined; onDone: () => void }) {
  const { t, error, list } = useI18n()
  // The page refreshes every minute. This form stays about the message that was open when it started.
  const [source] = useState(received)
  const [message, setMessage] = useState(source?.file ? '' : source?.text ?? '')
  /** Set when the supplier sent a file. Its text is the AI's copy, so it cannot be edited or left to the assistant. */
  const [sent, setSent] = useState<{ file: SourceFile; text: string } | null>(source?.file ? { file: source.file, text: source.text } : null)
  const [result, setResult] = useState<{ reading: Reading | undefined; count: number }>()
  const [tooLarge, setTooLarge] = useState(false)
  const picker = useRef<HTMLInputElement>(null)
  const show = (reading: Reading | undefined) => setResult((last) => ({ reading, count: (last?.count ?? 0) + 1 }))
  const ask = useAction((text: string) => post<Reading>(`/rfqs/${rfq.id}/reading`, { message: text }), (reading) => { setSent(null); show(reading) })
  const again = useAction((messageId: string) => post<Reading>(`/messages/${messageId}/reading`), show)
  const send = useAction((file: File) => upload<Upload>(`/rfqs/${rfq.id}/files`, file), (done) => { setSent(done); show(done.reading ?? undefined) })
  const leave = useAction((text: string) => post(`/rfqs/${rfq.id}/messages`, { message: text }), onDone)
  const busy = ask.isPending || again.isPending || send.isPending || leave.isPending
  const problem = ask.error ?? again.error ?? send.error ?? leave.error
  const reading = result?.reading
  /** The assistant already gave this exact message to a person. A new one it may try. */
  const canLeave = !sent && (source?.state !== 'NeedsPerson' || message.trim() !== source.text.trim())
  /** Only the last action may speak. */
  const start = (action: () => void) => { for (const m of [ask, again, send, leave]) m.reset(); setTooLarge(false); action() }
  const pick = (file: File | undefined) => {
    if (!file) return
    start(() => { if (file.size > maxBytes) setTooLarge(true); else send.mutate(file) })
  }
  return (
    <div ref={focusOnMount} tabIndex={-1} role="group" aria-label={`${t('recordQuote')} ${rfq.supplier}`} className="grid gap-6 bg-sunk p-4 outline-none sm:p-5">
      <form className="grid gap-3" onSubmit={(event) => { event.preventDefault(); start(() => ask.mutate(message)) }}>
        {sent ? <SourceMessage text={sent.text} file={sent.file} />
          : <Textarea label={t('message')} help={t('messageHelp')} name="message" optional required dir="auto" rows={4} maxLength={4000} value={message} onChange={(e) => setMessage(e.target.value)} />}
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
          {!sent && <Button type="submit" busy={ask.isPending} disabled={!message.trim() || busy}>{t('readMessage')}</Button>}
          {sent && sent.text && !reading && <Button busy={again.isPending} disabled={busy} onClick={() => start(() => again.mutate(sent.file.messageId))}>{t('readMessage')}</Button>}
          {canLeave && <Button busy={leave.isPending} disabled={!message.trim() || busy} onClick={() => start(() => leave.mutate(message))}>{t('leaveToAgent')}</Button>}
          <Button busy={send.isPending} disabled={busy} onClick={() => picker.current?.click()}><Paperclip aria-hidden className="size-4" />{t(sent ? 'otherFile' : 'addFile')}</Button>
          <input ref={picker} type="file" hidden aria-label={t('addFile')} accept="image/jpeg,image/png,image/webp,application/pdf" onChange={(e) => { pick(e.target.files?.[0]); e.target.value = '' }} />
          {sent && <Button kind="quiet" disabled={busy} onClick={() => start(() => { setSent(null); show(undefined) })}>{t('writeInstead')}</Button>}
          <p className="min-w-0 flex-1 basis-64 text-sm text-soft">{t('messagePrivacy')}</p>
        </div>
        {tooLarge ? <Notice>{t('errFile')}</Notice> : problem && <Notice>{error(problem)}</Notice>}
        <div role="status" className="grid gap-2">
          {!busy && !problem && reading && (reading.check.length > 0
            ? <Notice tone="warn">{t('readDone')} {t('readCheck', { list: list(reading.check.map((f) => t(labels[f]))) })}</Notice>
            : <p className="font-medium">{t(Object.values(reading.terms).some((v) => v !== null) ? 'readDone' : 'readNothing')}</p>)}
          {!busy && !problem && sent && reading && <Notice tone="warn">{t('fileCompare')}</Notice>}
        </div>
      </form>
      {/* A new reading starts a new form, so its values replace the old ones. */}
      <Terms key={result?.count ?? 0} rfq={rfq} request={request} reading={reading} messageId={sent?.file.messageId ?? reading?.messageId ?? source?.id} onDone={onDone} busy={busy} />
    </div>
  )
}

function Terms({ rfq, request, reading, messageId, onDone, busy }: { rfq: Rfq; request: PurchaseRequest; reading: Reading | undefined; messageId: string | undefined; onDone: () => void; busy: boolean }) {
  const { t, error } = useI18n()
  const found = reading?.terms
  const save = useAction((terms: QuoteTerms) => post(`/rfqs/${rfq.id}/quotes${messageId ? `?messageId=${messageId}` : ''}`, terms), onDone)
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    save.mutate(read(new FormData(event.currentTarget), found))
  }
  // A unit that does not fit the material is shown as the supplier wrote it. The comparison reports the problem.
  const units = [...new Set([...unitsLike(request.unit), ...[found?.priceUnit, found?.quantityUnit].filter((u) => u != null)])]
  const number = { type: 'number', inputMode: 'decimal', dir: 'ltr', step: 0.0001 } as const
  /** The value the AI found, with the supplier's own words under it. */
  const field = (name: QuoteField, help?: string) => {
    const q = reading?.quotes[name]
    const check = reading?.check.includes(name)
    return {
      label: t(labels[name]), defaultValue: found?.[name] == null ? '' : String(found[name]),
      help: q ? t('fromMessage', { q }) : help, check: check ? (q ? t('checkValue', { q }) : t('checkEmpty')) : undefined,
    }
  }
  const vat = found?.priceIncludesVat
  return (
    <form onSubmit={submit} aria-label={t('saveQuote')} className="grid gap-5">
      <p className="font-medium">{t('quoteHelp')}</p>
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Input {...field('unitPrice')} name="unitPrice" {...number} min={0.0001} />
        <Select {...field('priceUnit')} name="priceUnit"><option value="" />{units.map((u) => <option key={u} value={u}>{t(`per_${u}`)}</option>)}</Select>
        <Select {...field('currency')} name="currency"><option value="" />{['EGP', 'USD', 'EUR', 'SAR', 'AED'].map((c) => <option key={c}>{c}</option>)}</Select>
        <Select {...field('priceIncludesVat')} defaultValue={vat == null ? '' : vat ? 'yes' : 'no'} name="vat"><option value="" /><option value="yes">{t('yes')}</option><option value="no">{t('no')}</option></Select>
        <Input {...field('quantity')} name="quantity" {...number} min={0.0001} />
        <Select {...field('quantityUnit')} name="quantityUnit"><option value="" />{units.map((u) => <option key={u} value={u}>{t(u)}</option>)}</Select>
        <Input {...field('deliveryCost', t('deliveryCostHelp'))} name="deliveryCost" {...number} min={0} />
        <Input {...field('deliveryDate')} name="deliveryDate" type="date" />
        <Input {...field('validUntil')} defaultValue={found?.validUntil ? cairoDay(found.validUntil) : ''} name="validUntil" type="date" />
        <div className="sm:col-span-2 lg:col-span-3"><Input {...field('paymentTerms')} name="paymentTerms" dir="auto" maxLength={500} /></div>
      </div>
      {save.error && <Notice>{error(save.error)}</Notice>}
      <div className="flex gap-3"><Button kind="primary" type="submit" busy={save.isPending} disabled={busy}>{t('saveQuote')}</Button><Button kind="quiet" onClick={onDone}>{t('cancel')}</Button></div>
    </form>
  )
}
