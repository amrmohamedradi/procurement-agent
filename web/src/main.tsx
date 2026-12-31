import { QueryCache, QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router'
import { ApiError } from './api'
import { App } from './App'
import { setUser } from './data'
import { I18nProvider } from './i18n'
import './fonts'
import './styles.css'

const client: QueryClient = new QueryClient({
  // A 401 anywhere means the session ended, for example because the account was deactivated.
  queryCache: new QueryCache({
    onError: (error) => { if (error instanceof ApiError && error.status === 401) setUser(client, null) },
  }),
  defaultOptions: {
    queries: { retry: (count, error) => count < 2 && !(error instanceof ApiError && error.status >= 400 && error.status < 500) },
  },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={client}>
      <I18nProvider><BrowserRouter><App /></BrowserRouter></I18nProvider>
    </QueryClientProvider>
  </StrictMode>,
)
