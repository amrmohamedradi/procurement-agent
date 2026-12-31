import { Download } from 'lucide-react'
import type { Offer, SourceFile } from '../api'
import { useI18n } from '../i18n'

const dayNumber = (date: string) => Date.parse(`${date}T00:00:00Z`) / 86_400_000

/** Says how a delivery date compares with the day the site needs the material. */
export function Arrival({ date, neededBy }: { date: string; neededBy: string }) {
  const { t, days } = useI18n()
  const late = dayNumber(date) - dayNumber(neededBy)
  if (late > 0) return <span className="font-medium text-bad">{t('afterNeeded', { d: days(late) })}</span>
  return <span className="text-soft">{late === 0 ? t('onNeeded') : t('beforeNeeded', { d: days(-late) })}</span>
}

export function DeliveryRecord({ record }: { record: Offer['record'] }) {
  const { t } = useI18n()
  return <>{record.total === 0 ? t('noRecord') : t('recordOf', { a: record.onTime, b: record.total })}</>
}

/** The supplier's own words, always shown as plain text. If they sent a file, that comes first: its text is only the AI's copy. */
export function SourceMessage({ text, file, label }: { text: string; file: SourceFile | null; label?: string }) {
  const { t } = useI18n()
  return (
    <div className={`grid min-w-0 gap-3 ${file && text ? 'lg:grid-cols-2 lg:gap-5' : ''}`}>
      {file && <FileView file={file} label={label ?? t('supplierFile')} />}
      {file && !text && <p className="text-sm text-warn">{t('fileUnread')}</p>}
      {text && (
        <figure className="min-w-0">
          <figcaption className="text-sm text-soft">{file ? t('fileText') : label ?? t('message')}</figcaption>
          <blockquote dir="auto" tabIndex={0} className={`mt-1 ${file ? 'max-h-96' : 'max-h-48'} overflow-y-auto rounded-md bg-sunk px-3 py-2 break-words whitespace-pre-wrap`}>{text}</blockquote>
        </figure>
      )}
    </div>
  )
}

function FileView({ file, label }: { file: SourceFile; label: string }) {
  const { t } = useI18n()
  const address = `/api/messages/${file.messageId}/file`
  const picture = file.contentType.startsWith('image/')
  return (
    <figure className="min-w-0">
      <figcaption className="text-sm text-soft">{label}: <bdi>{file.name}</bdi></figcaption>
      {picture
        ? <a href={address} target="_blank" rel="noreferrer" title={t('openFile')} className="mt-1 inline-block max-w-full"><img src={address} alt={t('fileAlt')} className="max-h-96 max-w-full rounded-md border border-line bg-sheet" /></a>
        : <a href={address} download={file.name} className="mt-1 inline-flex min-h-11 items-center gap-2 font-medium underline"><Download aria-hidden className="size-4" />{t('downloadFile')}</a>}
    </figure>
  )
}

/** Says when a price is unusual for this contractor. */
export function MarketWarning({ offer }: { offer: Offer }) {
  const { t, percent } = useI18n()
  if (!offer.market?.far) return null
  return <>{t(offer.market.difference > 0 ? 'priceAbove' : 'priceBelow', { p: percent(Math.abs(offer.market.difference)) })}</>
}

/** Moves focus to a part that just opened, so keyboard and screen reader users follow it. */
export const focusOnMount = (element: HTMLElement | null) => { element?.focus() }
