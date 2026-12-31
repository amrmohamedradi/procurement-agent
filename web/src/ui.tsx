import { CircleAlert, LoaderCircle, TriangleAlert } from 'lucide-react'
import { useId, type ButtonHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type InputHTMLAttributes, type TextareaHTMLAttributes } from 'react'
import type { RequestStatus } from './api'
import { useI18n } from './i18n'

type Kind = 'primary' | 'secondary' | 'danger' | 'quiet'
const kinds: Record<Kind, string> = {
  primary: 'bg-ink text-sheet border-ink hover:bg-ink-2 active:bg-ink-2',
  secondary: 'bg-sheet text-ink border-edge hover:bg-sunk active:bg-line',
  danger: 'bg-sheet text-bad border-edge hover:bg-bad-wash active:bg-bad-wash',
  quiet: 'bg-transparent text-ink border-transparent hover:bg-sunk active:bg-line',
}
export const buttonClass = (kind: Kind = 'secondary') =>
  `inline-flex min-h-11 items-center justify-center gap-2 rounded-md border px-4 py-2 font-medium transition-colors duration-150 disabled:opacity-55 ${kinds[kind]}`

export function Button({ kind = 'secondary', busy = false, children, className = '', ...rest }:
  ButtonHTMLAttributes<HTMLButtonElement> & { kind?: Kind; busy?: boolean }) {
  return (
    <button type="button" {...rest} disabled={busy || rest.disabled} aria-busy={busy} className={`${buttonClass(kind)} ${className}`}>
      {busy && <LoaderCircle aria-hidden className="size-4 animate-spin" />}
      {children}
    </button>
  )
}

interface FieldProps { label: string; help?: string | undefined; check?: string | undefined; error?: string | undefined; optional?: boolean }

function Labelled({ label, help, check, error, optional, id, children }: FieldProps & { id: string; children: ReactNode }) {
  const { t } = useI18n()
  return (
    <div className="min-w-0">
      <label htmlFor={id} className="mb-1 block font-medium">
        {label}{optional && <span className="ms-1.5 text-sm font-normal text-soft">({t('optional')})</span>}
      </label>
      {children}
      {error ? <p id={`${id}-note`} className="mt-1 text-sm font-medium text-bad">{error}</p>
        : check ? <p id={`${id}-note`} className="mt-1 flex items-start gap-1 text-sm font-medium break-words text-warn"><TriangleAlert aria-hidden className="mt-1 size-3.5 shrink-0" /><span className="min-w-0" dir="auto">{check}</span></p>
        : help && <p id={`${id}-note`} dir="auto" className="mt-1 text-sm break-words text-soft">{help}</p>}
    </div>
  )
}
const describe = (id: string, { help, check, error }: FieldProps) =>
  ({ id, 'aria-invalid': !!error, 'data-check': check ? true : undefined, 'aria-describedby': help || check || error ? `${id}-note` : undefined })

export function Input({ label, help, check, error, optional, ...rest }: FieldProps & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId()
  const props = { label, help, check, error, ...(optional && { optional }) }
  return <Labelled {...props} id={id}><input {...rest} {...describe(id, props)} className="control" /></Labelled>
}

export function Textarea({ label, help, check, error, optional, ...rest }: FieldProps & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId()
  const props = { label, help, check, error, ...(optional && { optional }) }
  return <Labelled {...props} id={id}><textarea {...rest} {...describe(id, props)} className="control" /></Labelled>
}

export function Select({ label, help, check, error, optional, children, ...rest }: FieldProps & SelectHTMLAttributes<HTMLSelectElement>) {
  const id = useId()
  const props = { label, help, check, error, ...(optional && { optional }) }
  return <Labelled {...props} id={id}><select {...rest} {...describe(id, props)} className="control">{children}</select></Labelled>
}

export function Notice({ tone = 'bad', children }: { tone?: 'bad' | 'warn'; children: ReactNode }) {
  const Icon = tone === 'bad' ? CircleAlert : TriangleAlert
  return (
    <div role={tone === 'bad' ? 'alert' : undefined}
      className={`flex items-start gap-2 rounded-md px-3 py-2 ${tone === 'bad' ? 'bg-bad-wash text-bad' : 'bg-warn-wash text-warn'}`}>
      <Icon aria-hidden className="mt-1 size-4 shrink-0" /><div className="min-w-0">{children}</div>
    </div>
  )
}

const statusTone: Record<RequestStatus, string> = {
  New: 'text-soft', CollectingQuotes: 'text-ink', AwaitingDecision: 'text-warn', Ordered: 'text-good', Delivered: 'text-soft',
}
export function Status({ value }: { value: RequestStatus }) {
  const { t } = useI18n()
  return <span className={`text-sm font-medium whitespace-nowrap ${statusTone[value]}`}>{t(value)}</span>
}

/** Loading, error and data in one place, so no screen forgets a state. */
export function Loaded<T>({ query, children }: {
  query: { data: T | undefined; error: unknown; refetch: () => unknown }; children: (data: T) => ReactNode
}) {
  const { t, error } = useI18n()
  if (query.data !== undefined) return <>{query.error ? <div className="mb-4"><Notice>{error(query.error)}</Notice></div> : null}{children(query.data)}</>
  if (query.error)
    return <div className="grid justify-items-start gap-3"><Notice>{error(query.error)}</Notice><Button onClick={() => query.refetch()}>{t('retry')}</Button></div>
  return (
    <div role="status" aria-label={t('loading')} className="grid animate-pulse gap-3">
      <div className="h-8 w-2/5 rounded bg-line" /><div className="h-14 rounded bg-sunk" /><div className="h-14 rounded bg-sunk" /><div className="h-14 rounded bg-sunk" />
    </div>
  )
}

export function Fact({ label, children }: { label: string; children: ReactNode }) {
  return <div className="min-w-0"><dt className="text-sm text-soft">{label}</dt><dd className="break-words">{children}</dd></div>
}
