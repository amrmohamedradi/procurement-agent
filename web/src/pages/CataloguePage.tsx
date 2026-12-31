import { Plus } from 'lucide-react'
import { useState, type ReactNode, type SubmitEvent } from 'react'
import { post, units, type Material } from '../api'
import { useAction, useMaterials, useSites, useSuppliers } from '../data'
import { useI18n } from '../i18n'
import { Button, Input, Loaded, Notice, Select } from '../ui'

export function CataloguePage() {
  const { t, list: join, language } = useI18n()
  const [suppliers, materials, sites] = [useSuppliers(), useMaterials(), useSites()]
  const name = (m: Material) => (language === 'ar' ? m.nameAr : m.nameEn)
  return (
    <>
      <h1 className="mb-8 text-2xl">{t('catalogue')}</h1>
      <Loaded query={materials}>{(all) => (
        <div className="grid gap-12">
          <Section title={t('suppliers')} add={t('addSupplier')} path="/suppliers"
            read={(form) => ({ name: form.get('name'), contact: form.get('contact'), materialIds: form.getAll('materialIds') })}
            check={(form) => (form.getAll('materialIds').length ? null : t('chooseOne'))}
            fields={<>
              <Input label={t('name')} name="name" maxLength={200} required />
              <Input label={t('contact')} name="contact" dir="ltr" maxLength={200} required />
              <fieldset className="sm:col-span-2">
                <legend className="mb-1 font-medium">{t('sells')}</legend>
                <div className="flex flex-wrap gap-x-6">
                  {all.map((m) => <label key={m.id} className="flex min-h-11 items-center gap-2"><input type="checkbox" name="materialIds" value={m.id} className="size-5 accent-ink" />{name(m)}</label>)}
                </div>
              </fieldset>
            </>}>
            <Loaded query={suppliers}>{(list) => <Rows rows={list.map((s) => ({
              id: s.id, main: s.name, side: s.contact, note: join(s.materialIds.map((id) => all.find((m) => m.id === id)).filter((m) => !!m).map(name)),
            }))} />}</Loaded>
          </Section>
          <Section title={t('materials')} add={t('addMaterial')} path="/materials"
            fields={<>
              <Input label={t('nameAr')} name="nameAr" dir="rtl" maxLength={200} required />
              <Input label={t('nameEn')} name="nameEn" dir="ltr" maxLength={200} required />
              <Input label={t('code')} name="code" dir="ltr" maxLength={50} required />
              <Select label={t('unit')} name="defaultUnit" required>{units.map((u) => <option key={u} value={u}>{t(u)}</option>)}</Select>
            </>}>
            <Rows rows={all.map((m) => ({ id: m.id, main: name(m), side: m.code, note: t(m.defaultUnit) }))} />
          </Section>
          <Section title={t('sites')} add={t('addSite')} path="/sites"
            fields={<><Input label={t('name')} name="name" maxLength={200} required /><Input label={t('address')} name="address" maxLength={500} required /></>}>
            <Loaded query={sites}>{(list) => <Rows rows={list.map((s) => ({ id: s.id, main: s.name, side: '', note: s.address }))} />}</Loaded>
          </Section>
        </div>
      )}</Loaded>
    </>
  )
}

function Rows({ rows }: { rows: { id: string; main: string; side: string; note: string }[] }) {
  const { t } = useI18n()
  if (rows.length === 0) return <p className="text-soft">{t('none')}</p>
  return (
    <ul className="divide-y divide-line border-y border-line bg-sheet">
      {rows.map((r) => (
        <li key={r.id} className="grid gap-x-4 px-3 py-2.5 sm:grid-cols-[2fr_2fr_1.5fr] sm:px-4">
          <span className="font-medium"><bdi>{r.main}</bdi></span><span className="text-soft">{r.note}</span><span className="text-sm text-soft sm:text-end"><bdi>{r.side}</bdi></span>
        </li>
      ))}
    </ul>
  )
}

function Section({ title, add, path, fields, children, read = (f) => Object.fromEntries(f), check = () => null }: {
  title: string; add: string; path: string; fields: ReactNode; children: ReactNode
  read?: (form: FormData) => object; check?: (form: FormData) => string | null
}) {
  const { t, error } = useI18n()
  const [open, setOpen] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  const save = useAction((body: object) => post(path, body), () => setOpen(false))
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const found = check(form)
    setProblem(found)
    if (!found) save.mutate(read(form))
  }
  return (
    <section>
      <div className="mb-2 flex items-center justify-between gap-3">
        <h2 className="text-lg">{title}</h2>
        {!open && <Button kind="quiet" onClick={() => { save.reset(); setOpen(true) }}><Plus aria-hidden className="size-4" />{add}</Button>}
      </div>
      {open && (
        <form onSubmit={submit} className="mb-4 grid gap-4 bg-sunk p-4 sm:grid-cols-2">
          {fields}
          {(problem ?? save.error) && <div className="sm:col-span-2"><Notice>{problem ?? error(save.error)}</Notice></div>}
          <div className="flex gap-3 sm:col-span-2"><Button kind="primary" type="submit" busy={save.isPending}>{t('save')}</Button><Button kind="quiet" onClick={() => setOpen(false)}>{t('cancel')}</Button></div>
        </form>
      )}
      {children}
    </section>
  )
}
