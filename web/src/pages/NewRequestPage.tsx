import { useState, type SubmitEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { post, units, type PurchaseRequest, type Unit } from '../api'
import { cairoToday, useAction, useMaterials, useSites } from '../data'
import { useI18n } from '../i18n'
import { Button, buttonClass, Input, Loaded, Notice, Select } from '../ui'

const families: Unit[][] = [['Tonne', 'Kilogram', 'CementBag50Kg'], ['Piece', 'ThousandPieces'], ['CubicMetre']]
export const unitsLike = (unit: Unit | undefined) => families.find((f) => unit && f.includes(unit)) ?? units

export function NewRequestPage() {
  const { t, error, language } = useI18n()
  const navigate = useNavigate()
  const sites = useSites()
  const materials = useMaterials()
  const [materialId, setMaterialId] = useState('')
  const material = materials.data?.find((m) => m.id === materialId)
  const create = useAction((body: object) => post<PurchaseRequest>('/requests', body), (r) => navigate(`/requests/${r.id}`))

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = Object.fromEntries(new FormData(event.currentTarget))
    create.mutate({ ...form, quantity: Number(form.quantity) })
  }

  return (
    <>
      <h1 className="mb-6 text-2xl">{t('newRequest')}</h1>
      <Loaded query={sites}>{(siteList) => <Loaded query={materials}>{(materialList) =>
        siteList.length === 0 || materialList.length === 0 ? <p>{t('noCatalogue')}</p> : (
          <form onSubmit={submit} className="grid max-w-xl gap-5">
            <Select label={t('material')} name="materialId" required value={materialId} onChange={(e) => setMaterialId(e.target.value)}>
              <option value="" />
              {materialList.map((m) => <option key={m.id} value={m.id}>{language === 'ar' ? m.nameAr : m.nameEn}</option>)}
            </Select>
            <div className="grid grid-cols-2 gap-4">
              <Input label={t('quantity')} name="quantity" type="number" inputMode="decimal" dir="ltr" min="0.0001" step="any" required />
              <Select label={t('unit')} name="unit" key={material?.defaultUnit} defaultValue={material?.defaultUnit} required>
                {unitsLike(material?.defaultUnit).map((u) => <option key={u} value={u}>{t(u)}</option>)}
              </Select>
            </div>
            <Select label={t('site')} name="siteId" required defaultValue={siteList.length === 1 ? siteList[0]!.id : ''}>
              <option value="" />
              {siteList.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
            </Select>
            <Input label={t('neededBy')} name="neededBy" type="date" min={cairoToday()} required />
            {create.error && <Notice>{error(create.error)}</Notice>}
            <div className="flex gap-3">
              <Button kind="primary" type="submit" busy={create.isPending}>{t('sendRequest')}</Button>
              <Link to="/" className={buttonClass('quiet')}>{t('cancel')}</Link>
            </div>
          </form>
        )}</Loaded>}</Loaded>
    </>
  )
}
