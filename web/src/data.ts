import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { ApiError, get, type Alert, type Comparison, type Material, type PriceHistory, type PurchaseRequest, type Site, type Supplier, type User } from './api'

export const useMe = () => useQuery({
  queryKey: ['me'], staleTime: 60_000,
  queryFn: async () => {
    try { return await get<User>('/auth/me') } catch (e) { if (e instanceof ApiError && e.status === 401) return null; throw e }
  },
})
/** Switches person. Everything the last one loaded is dropped, so the next one never sees it. */
export function setUser(client: QueryClient, user: User | null) {
  client.removeQueries({ predicate: (query) => query.queryKey[0] !== 'me' })
  client.setQueryData(['me'], user)
}
/** The password of the public demo. null on every other installation. */
export const useDemo = () => useQuery({ queryKey: ['demo'], staleTime: Infinity, queryFn: () => get<{ password: string | null }>('/auth/demo') }).data?.password ?? null
export const useRequests = () => useQuery({ queryKey: ['requests'], queryFn: () => get<PurchaseRequest[]>('/requests') })
export const useRequest = (id: string) => useQuery({ queryKey: ['requests', id], queryFn: () => get<PurchaseRequest>(`/requests/${id}`) })
export const useComparison = (id: string) =>
  useQuery({ queryKey: ['requests', id, 'comparison'], queryFn: () => get<Comparison>(`/requests/${id}/comparison`), refetchInterval: 60_000 })
export const useSites = () => useQuery({ queryKey: ['sites'], queryFn: () => get<Site[]>('/sites') })
export const useMaterials = () => useQuery({ queryKey: ['materials'], queryFn: () => get<Material[]>('/materials') })
export const useSuppliers = () => useQuery({ queryKey: ['suppliers'], queryFn: () => get<Supplier[]>('/suppliers') })

export const useAlerts = (enabled: boolean) => useQuery({ queryKey: ['alerts'], queryFn: () => get<Alert[]>('/alerts'), enabled, refetchInterval: 60_000 })
export const usePrices = (materialId: string) => useQuery({ queryKey: ['prices', materialId], queryFn: () => get<PriceHistory>(`/materials/${materialId}/prices`) })

/**
 * Stays busy until the page shows the new state, so nobody can act on a quote that was just replaced.
 * It refreshes after a failure too, because a conflict means this page is out of date.
 */
export function useAction<TInput, TOutput>(run: (input: TInput) => Promise<TOutput>, onDone?: (output: TOutput) => void) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: run,
    onSuccess: async (output) => { await client.invalidateQueries(); onDone?.(output) },
    onError: () => client.invalidateQueries(),
  })
}

/** The current time, updated often enough for a countdown in minutes. */
export function useNow() {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 20_000)
    return () => clearInterval(timer)
  }, [])
  return now
}

export const cairoToday = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Cairo' }).format(new Date())
