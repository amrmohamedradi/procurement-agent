import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import type { PriceHistory } from '../api'
import { useMaterials, usePrices } from '../data'
import { useI18n } from '../i18n'
import { Button, Loaded, Select } from '../ui'
import { PriceChart } from './PriceChart'

const shortList = 10

export function PricesPage() {
  const { t, language } = useI18n()
  const materials = useMaterials()
  const [params, setParams] = useSearchParams()
  return (
    <>
      <h1 className="text-2xl">{t('prices')}</h1>
      <p className="mt-1 mb-6 max-w-prose text-soft">{t('pricesHelp')}</p>
      <Loaded query={materials}>{(all) => {
        const chosen = all.find((m) => m.id === params.get('material')) ?? all.find((m) => m.code === 'rebar-16') ?? all[0]
        return chosen === undefined ? <p>{t('noCatalogue')}</p> : (
          <>
            <div className="mb-8 max-w-sm">
              <Select label={t('material')} value={chosen.id} onChange={(e) => setParams({ material: e.target.value }, { replace: true })}>
                {all.map((m) => <option key={m.id} value={m.id}>{language === 'ar' ? m.nameAr : m.nameEn}</option>)}
              </Select>
            </div>
            <History key={chosen.id} materialId={chosen.id} />
          </>
        )
      }}</Loaded>
    </>
  )
}

function History({ materialId }: { materialId: string }) {
  const { t } = useI18n()
  return (
    <Loaded query={usePrices(materialId)}>{(history) => history.prices.length === 0
      ? <div className="max-w-prose"><h2 className="text-lg">{t('noPrices')}</h2><p className="text-soft">{t('noPricesHelp')}</p></div>
      : <Prices history={history} />}
    </Loaded>
  )
}

function Prices({ history }: { history: PriceHistory }) {
  const { t, money, moment } = useI18n()
  const { market, prices, unit } = history
  const [supplier, setSupplier] = useState('')
  const [open, setOpen] = useState(false)
  const suppliers = [...new Set(prices.map((p) => p.supplier))].sort()
  const rows = prices.filter((p) => !supplier || p.supplier === supplier).reverse()
  return (
    <div className="grid gap-8">
      <section className="min-w-0">
        <div className="mb-4 flex flex-wrap items-end justify-between gap-x-8 gap-y-4">
          <div className="max-w-prose">
            <h2 className="text-lg">{market ? t('marketNow', { x: money(market.median), unit: t(`per_${unit}`) }) : t('marketFew')}</h2>
            {market && <p className="text-soft">{t('marketFrom', { n: market.quotes, d: market.days })}</p>}
          </div>
          <div className="w-full sm:w-72">
            <Select label={t('showSupplier')} value={supplier} onChange={(e) => setSupplier(e.target.value)}>
              <option value="">{t('allSuppliers')}</option>{suppliers.map((s) => <option key={s}>{s}</option>)}
            </Select>
          </div>
        </div>
        <PriceChart prices={prices} market={market} supplier={supplier} />
      </section>
      <section className="min-w-0">
        <table className="w-full border-y border-line bg-sheet">
          <thead><tr className="border-b border-line text-sm text-soft">
            <th scope="col" className="px-3 py-2 text-start font-normal">{t('date')}</th><th scope="col" className="px-3 py-2 text-start font-normal">{t('supplier')}</th>
            <th scope="col" className="px-3 py-2 text-end font-normal">{t('price')} {t(`per_${unit}`)}</th>
          </tr></thead>
          <tbody>{(open ? rows : rows.slice(0, shortList)).map((p) => (
            <tr key={p.requestId + p.supplier} className="border-line not-first:border-t">
              <td className="px-1 sm:whitespace-nowrap"><Link to={`/requests/${p.requestId}`} title={t('seeRequest')} className="inline-flex min-h-11 items-center px-2 underline">{moment(p.at)}</Link></td>
              <td className="px-3 py-2"><bdi>{p.supplier}</bdi></td>
              <td className="px-3 py-2 text-end font-medium whitespace-nowrap">{money(p.price)}</td>
            </tr>
          ))}</tbody>
        </table>
        {!open && rows.length > shortList && <Button kind="quiet" className="mt-1" onClick={() => setOpen(true)}>{t('showAll', { n: rows.length })}</Button>}
      </section>
    </div>
  )
}
