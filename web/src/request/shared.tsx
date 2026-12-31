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

/** Moves focus to a part that just opened, so keyboard and screen reader users follow it. */
export const focusOnMount = (element: HTMLElement | null) => { element?.focus() }
