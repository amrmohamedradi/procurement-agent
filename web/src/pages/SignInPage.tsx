import { useQueryClient } from '@tanstack/react-query'
import { Languages } from 'lucide-react'
import { useState, type SubmitEvent } from 'react'
import { ApiError, post, type User } from '../api'
import { setUser } from '../data'
import { useI18n } from '../i18n'
import { Button, buttonClass, Input, Notice } from '../ui'

export function SignInPage() {
  const { t, toggle, error: explain } = useI18n()
  const client = useQueryClient()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)

  const submit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault()
    setBusy(true)
    try {
      setUser(client, await post<User>('/auth/sign-in', Object.fromEntries(new FormData(event.currentTarget))))
    } catch (e) { setError(e); setBusy(false) }
  }

  return (
    <main className="mx-auto grid min-h-dvh max-w-sm content-center gap-6 p-6">
      <div>
        <h1 className="flex items-center gap-3 text-3xl"><img src="/favicon.svg" alt="" className="size-10" />{t('app')}</h1>
        <p className="mt-3 text-soft">{t('signInHelp')}</p>
      </div>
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
