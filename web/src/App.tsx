import { useQueryClient } from '@tanstack/react-query'
import { Languages, LogOut } from 'lucide-react'
import { useState } from 'react'
import { Link, NavLink, Route, Routes } from 'react-router'
import { ApiError, post, type User } from './api'
import { setUser, useMe } from './data'
import { useI18n } from './i18n'
import { CataloguePage } from './pages/CataloguePage'
import { NewRequestPage } from './pages/NewRequestPage'
import { PricesPage } from './pages/PricesPage'
import { RequestsPage } from './pages/RequestsPage'
import { SignInPage } from './pages/SignInPage'
import { TeamPage } from './pages/TeamPage'
import { RequestPage } from './request/RequestPage'
import { buttonClass, Loaded, Notice } from './ui'

export function App() {
  const me = useMe()
  if (me.data === null) return <SignInPage />
  if (!me.data) return <main className="mx-auto max-w-3xl p-6"><Loaded query={me}>{() => null}</Loaded></main>
  return <Shell user={me.data} />
}

function Shell({ user }: { user: User }) {
  const { t, toggle } = useI18n()
  const client = useQueryClient()
  const [failed, setFailed] = useState(false)
  const buyer = user.role !== 'SiteEngineer'
  const signOut = async () => {
    try { await post('/auth/sign-out') } catch (error) {
      // Still signed in on the server: saying "signed out" here would be a lie. A 401 means it already ended.
      if (!(error instanceof ApiError && error.status === 401)) { setFailed(true); return }
    }
    setUser(client, null)
  }
  const link = ({ isActive }: { isActive: boolean }) =>
    `flex min-h-11 items-center border-b-2 px-1 whitespace-nowrap ${isActive ? 'border-ink font-semibold' : 'border-transparent text-soft hover:text-ink'}`

  return (
    <>
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:z-10 focus:bg-sheet focus:p-3">{t('skip')}</a>
      <header className="border-b border-line bg-sheet">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-x-6 px-4 sm:px-6">
          <Link to="/" className="flex items-center gap-2 py-3 text-lg font-semibold"><img src="/favicon.svg" alt="" className="size-6" />{t('app')}</Link>
          <nav className="order-last flex w-full gap-5 overflow-x-auto sm:order-none sm:w-auto">
            <NavLink to="/" end className={link}>{t('requests')}</NavLink>
            {buyer && <NavLink to="/prices" className={link}>{t('prices')}</NavLink>}
            {buyer && <NavLink to="/catalogue" className={link}>{t('catalogue')}</NavLink>}
            {user.role === 'Manager' && <NavLink to="/team" className={link}>{t('team')}</NavLink>}
          </nav>
          <div className="ms-auto flex items-center gap-1">
            <span className="hidden text-sm text-soft md:block"><bdi>{user.displayName}</bdi> ({t(user.role)})</span>
            <button type="button" onClick={toggle} className={buttonClass('quiet')}><Languages aria-hidden className="size-4" />{t('otherLanguage')}</button>
            <button type="button" onClick={signOut} aria-label={t('signOut')} title={t('signOut')} className={buttonClass('quiet')}>
              <LogOut aria-hidden className="size-4 rtl:-scale-x-100" />
            </button>
          </div>
        </div>
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-6xl px-4 pt-6 pb-20 outline-none sm:px-6 sm:pt-8">
        {failed && <div className="mb-4"><Notice>{t('signOutFailed')}</Notice></div>}
        <Routes>
          <Route index element={<RequestsPage user={user} />} />
          <Route path="requests/new" element={<NewRequestPage />} />
          <Route path="requests/:id" element={<RequestPage user={user} />} />
          {buyer && <Route path="prices" element={<PricesPage />} />}
          {buyer && <Route path="catalogue" element={<CataloguePage />} />}
          {user.role === 'Manager' && <Route path="team" element={<TeamPage user={user} />} />}
          <Route path="*" element={<p>{t('pageNotFound')} <Link to="/" className="underline">{t('back')}</Link></p>} />
        </Routes>
      </main>
    </>
  )
}
