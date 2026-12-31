import { useQueryClient } from '@tanstack/react-query'
import { Languages } from 'lucide-react'
import { useState, type SubmitEvent } from 'react'
import { ApiError, post, type Role, type User } from '../api'
import { setUser, useDemo } from '../data'
import { useI18n } from '../i18n'
import { Button, buttonClass, Input, Notice } from '../ui'

const demoAccounts = [['ProcurementOfficer', 'officer'], ['Manager', 'manager'], ['SiteEngineer', 'engineer']] as const satisfies [Role, string][]

export function SignInPage() {
  const { t, toggle, error: explain } = useI18n()
  const client = useQueryClient()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)

  const demo = useDemo()

  const signIn = async (account: object) => {
    setBusy(true)
    try {
      setUser(client, await post<User>('/auth/sign-in', account))
    } catch (e) { setError(e); setBusy(false) }
  }
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    void signIn(Object.fromEntries(new FormData(event.currentTarget)))
  }

  return (
    <main className="mx-auto grid min-h-dvh max-w-sm content-center gap-6 p-6">
      <div>
        <h1 className="flex items-center gap-3 text-3xl"><img src="/favicon.svg" alt="" className="size-10" />{t('app')}</h1>
        <p className="mt-3 text-soft">{t('signInHelp')}</p>
      </div>
      {demo && (
        <section aria-labelledby="demo" className="grid gap-3">
          <h2 id="demo" className="text-xl">{t('demoTitle')}</h2>
          <ul className="divide-y divide-line border-y border-line bg-sheet">
            {demoAccounts.map(([role, mailbox]) => (
              <li key={role}>
                <button type="button" disabled={busy} onClick={() => void signIn({ email: `${mailbox}@nile.test`, password: demo })}
                  className="block min-h-14 w-full px-3 py-2 text-start transition-colors duration-150 hover:bg-sunk active:bg-line disabled:opacity-55">
                  <span className="block font-medium">{t(role)}</span><span className="block text-sm text-soft">{t(`demo${role}`)}</span>
                </button>
              </li>
            ))}
          </ul>
          <p className="text-sm text-soft">{t('demoHelp')}</p>
          <h2 className="mt-3 text-xl">{t('ownAccount')}</h2>
        </section>
      )}
      <form onSubmit={submit} className="grid gap-4">
        <Input label={t('email')} name="email" type="email" dir="ltr" autoComplete="username" required />
        <Input label={t('password')} name="password" type="password" dir="ltr" autoComplete="current-password" required />
        {error !== null && <Notice>{error instanceof ApiError && error.status === 401 ? t('wrongLogin') : explain(error)}</Notice>}
        <Button kind="primary" type="submit" busy={busy}>{t('signIn')}</Button>
      </form>
      <button type="button" onClick={toggle} className={`${buttonClass('quiet')} justify-self-start`}><Languages aria-hidden className="size-4" />{t('otherLanguage')}</button>
    </main>
  )
}
