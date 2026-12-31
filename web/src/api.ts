export type Role = 'SiteEngineer' | 'ProcurementOfficer' | 'Manager'
export const units = ['Kilogram', 'Tonne', 'CementBag50Kg', 'Piece', 'ThousandPieces', 'CubicMetre'] as const
export type Unit = (typeof units)[number]
export type RequestStatus = 'New' | 'CollectingQuotes' | 'AwaitingDecision' | 'Ordered' | 'Delivered'
export type DecisionKind = 'Approved' | 'Rejected' | 'AnotherRound'
export type QuoteProblem =
  | 'MissingPrice' | 'MissingCurrency' | 'MissingPriceUnit' | 'MissingVat' | 'MissingQuantity' | 'MissingDeliveryCost'
  | 'MissingDeliveryDate' | 'MissingValidity' | 'MissingPaymentTerms' | 'NotInEgp' | 'Expired' | 'DeliveryDatePassed'
  | 'WrongUnit' | 'QuantityTooSmall' | 'UnusableTotal'

export interface User { id: string; email: string; displayName: string; role: Role; isActive: boolean }
export interface Site { id: string; name: string; address: string }
export interface Material { id: string; code: string; nameAr: string; nameEn: string; defaultUnit: Unit }
export interface Supplier { id: string; name: string; contact: string; materialIds: string[] }
export interface PurchaseRequest {
  id: string; site: string; materialAr: string; materialEn: string; quantity: number; unit: Unit
  neededBy: string; requestedBy: string; createdAt: string; status: RequestStatus
}
/** null means the supplier did not say. It is never filled with a guess. */
export interface QuoteTerms {
  unitPrice: number | null; currency: string | null; priceUnit: Unit | null; priceIncludesVat: boolean | null
  quantity: number | null; quantityUnit: Unit | null; deliveryCost: number | null; deliveryDate: string | null
  validUntil: string | null; paymentTerms: string | null
}
export type QuoteField = keyof QuoteTerms
/** What the AI found in a message. Not a quote yet: a person checks it and saves it. */
export interface Reading { messageId: string; terms: QuoteTerms; check: QuoteField[]; quotes: Partial<Record<QuoteField, string>> }
/** The newest message of one supplier. unclear lists the fields that stopped the agent. */
export interface Message { id: string; rfqId: string; text: string; receivedAt: string; state: 'Waiting' | 'NeedsPerson' | 'Quoted'; unclear: QuoteField[] }
export type AgentOutcome = 'Drafted' | 'WaitingForSuppliers' | 'NeedsPerson' | 'Unfinished'
export interface Rfq { id: string; supplier: string; round: number; sentAt: string; hasQuote: boolean }
export interface Score { cost: number; reliability: number; delivery: number; total: number }
export interface Offer {
  quoteId: string; rfqId: string; supplier: string; recommended: boolean; terms: QuoteTerms
  cost: { goodsBeforeVat: number; vat: number; delivery: number; total: number } | null
  extraCostOverCheapest: number | null; score: Score | null; daysLate: number
  record: { onTime: number; total: number; score: number }; problems: QuoteProblem[]
  /** byAgent means that no person checked the values before they were saved. */
  source: { byAgent: boolean; message: string | null; newer: string | null }
}
export interface Draft {
  id: string; quoteId: string; supplier: string; quantity: number; unit: Unit
  goodsBeforeVat: number; vat: number; delivery: number; total: number; deliveryDate: string; paymentTerms: string
  validUntil: string; createdAt: string; decision: DecisionKind | null; decidedBy: string | null; note: string | null
  orderId: string | null; deliveredOn: string | null
}
export interface Comparison { request: PurchaseRequest; nextRound: number; agentHasWork: boolean; rfqs: Rfq[]; messages: Message[]; offers: Offer[]; drafts: Draft[] }
export interface AuditExport {
  request: PurchaseRequest
  entries: { occurredAt: string; actorType: 'User' | 'Agent' | 'System'; actor: string | null; action: string; entityId: string; data: Record<string, unknown> }[]
}

export class ApiError extends Error {
  constructor(readonly status: number, readonly detail: string) { super(detail || `HTTP ${status}`) }
}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response
  try {
    response = await fetch(`/api${path}`, init)
  } catch {
    throw new ApiError(0, '')
  }
  const text = await response.text()
  let body: unknown = null
  try { body = text ? JSON.parse(text) : null } catch { /* a proxy may answer with HTML */ }
  if (!response.ok) throw new ApiError(response.status, (body as { detail?: string } | null)?.detail ?? '')
  return body as T
}

export const get = <T>(path: string) => call<T>(path)
export const post = <T = unknown>(path: string, body: unknown = {}) =>
  call<T>(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
