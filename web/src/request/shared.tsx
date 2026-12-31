import type { Offer } from '../api'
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

/** The supplier's own words, always shown as plain text. */
export function SourceMessage({ text, label }: { text: string; label?: string }) {
  const { t } = useI18n()
  return (
    <figure className="min-w-0">
      <figcaption className="text-sm text-soft">{label ?? t('message')}</figcaption>
      <blockquote dir="auto" tabIndex={0} className="mt-1 max-h-48 overflow-y-auto rounded-md bg-sunk px-3 py-2 break-words whitespace-pre-wrap">{text}</blockquote>
    </figure>
  )
}

/** Moves focus to a part that just opened, so keyboard and screen reader users follow it. */
export const focusOnMount = (element: HTMLElement | null) => { element?.focus() }
