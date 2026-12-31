import { useQuery } from '@tanstack/react-query'
import { Plus } from 'lucide-react'
import { useState, type SubmitEvent } from 'react'
import { get, post, type Role, type User } from '../api'
import { useAction, useDemo } from '../data'
import { useI18n } from '../i18n'
import { Button, Input, Loaded, Notice, Select } from '../ui'

const roles: Role[] = ['SiteEngineer', 'ProcurementOfficer', 'Manager']

export function TeamPage({ user }: { user: User }) {
  const { t, error } = useI18n()
  const users = useQuery({ queryKey: ['users'], queryFn: () => get<User[]>('/users') })
  const fixed = useDemo() !== null // the public demo's accounts cannot be changed
  const [adding, setAdding] = useState(false)
  const [asking, setAsking] = useState<string | null>(null)
  const create = useAction((body: object) => post('/users', body), () => setAdding(false))
  const deactivate = useAction((id: string) => post(`/users/${id}/deactivate`), () => setAsking(null))
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    create.mutate(Object.fromEntries(new FormData(event.currentTarget)))
  }
  return (
    <>
      <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl">{t('team')}</h1>
        {!adding && !fixed && <Button kind="primary" onClick={() => { create.reset(); setAdding(true) }}><Plus aria-hidden className="size-4" />{t('addUser')}</Button>}
      </div>
      {adding && (
        <form onSubmit={submit} className="mb-6 grid gap-4 bg-sunk p-4 sm:grid-cols-2">
          <Input label={t('name')} name="displayName" maxLength={100} autoComplete="off" required />
          <Select label={t('role')} name="role" required>{roles.map((r) => <option key={r} value={r}>{t(r)}</option>)}</Select>
          <Input label={t('email')} name="email" type="email" dir="ltr" maxLength={254} autoComplete="off" required />
          <Input label={t('password')} name="password" type="password" dir="ltr" minLength={12} maxLength={128} autoComplete="new-password" help={t('passwordHelp')} required />
          {create.error && <div className="sm:col-span-2"><Notice>{error(create.error)}</Notice></div>}
          <div className="flex gap-3 sm:col-span-2"><Button kind="primary" type="submit" busy={create.isPending}>{t('save')}</Button><Button kind="quiet" onClick={() => setAdding(false)}>{t('cancel')}</Button></div>
        </form>
      )}
      {deactivate.error && <div className="mb-4"><Notice>{error(deactivate.error)}</Notice></div>}
      <Loaded query={users}>{(list) => (
        <ul className="divide-y divide-line border-y border-line bg-sheet">
          {list.map((u) => (
            <li key={u.id} className="grid min-h-16 items-center gap-x-4 gap-y-1 px-3 py-2 sm:grid-cols-[minmax(0,1fr)_9rem_minmax(8rem,auto)] sm:px-4">
              <div className="min-w-0"><bdi className="font-medium">{u.displayName}</bdi>{u.id === user.id && <span className="text-soft"> ({t('you')})</span>}<span className="block truncate text-sm text-soft"><bdi>{u.email}</bdi></span></div>
              <span>{t(u.role)}</span>
              {!u.isActive ? <span className="text-sm text-soft">{t('inactive')}</span> : u.id === user.id || fixed ? null
                : asking === u.id ? <span className="flex flex-wrap items-center gap-2 text-sm">{t('deactivateAsk')}<Button kind="danger" busy={deactivate.isPending} onClick={() => deactivate.mutate(u.id)}>{t('deactivate')}</Button><Button kind="quiet" onClick={() => setAsking(null)}>{t('cancel')}</Button></span>
                : <Button kind="quiet" className="justify-self-start sm:justify-self-end" onClick={() => setAsking(u.id)}>{t('deactivate')}</Button>}
            </li>
          ))}
        </ul>
      )}</Loaded>
    </>
  )
}
