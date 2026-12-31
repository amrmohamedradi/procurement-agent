import { useEffect, useRef, useState, type PointerEvent } from 'react'
import type { Market, Price } from '../api'
import { useNow } from '../data'
import { useI18n } from '../i18n'

const height = 300
const pad = { top: 16, right: 16, bottom: 32, left: 64 }
const dayMs = 86_400_000

/** Round steps such as 500 or 2,000, about four of them. */
function ticks(low: number, high: number) {
  const rough = (high - low) / 4
  const power = 10 ** Math.floor(Math.log10(rough))
  const step = [1, 2, 5, 10].map((n) => n * power).find((s) => s >= rough)!
  const first = Math.ceil(low / step)
  return Array.from({ length: Math.floor(high / step) - first + 1 }, (_, i) => (first + i) * step)
}

/**
 * One dot per price. All dots have one colour, because the question is "is this price normal", not "who is who".
 * Choosing a supplier makes theirs dark, joins them with a line and fades the others.
 */
export function PriceChart({ prices, market, supplier }: { prices: Price[]; market: Market | null; supplier: string }) {
  const { t, money, number, moment, shortDay } = useI18n()
  const now = useNow()
  const frame = useRef<HTMLDivElement>(null)
  const [width, setWidth] = useState(0)
  const [near, setNear] = useState<Price | null>(null)
  useEffect(() => {
    const observer = new ResizeObserver(([entry]) => setWidth(entry!.contentRect.width))
    observer.observe(frame.current!)
    return () => observer.disconnect()
  }, [])

  const start = Math.min(...prices.map((p) => Date.parse(p.at)), now - 30 * dayMs)
  const values = [...prices.map((p) => p.price), ...(market ? [market.median * 0.9, market.median * 1.1] : [])]
  const [least, most] = [Math.min(...values), Math.max(...values)]
  const margin = (most - least) * 0.08 || most * 0.05
  const [low, high] = [Math.max(0, least - margin), most + margin]
  const x = (at: number) => pad.left + ((at - start) / (now - start)) * (width - pad.left - pad.right)
  const y = (price: number) => pad.top + ((high - price) / (high - low)) * (height - pad.top - pad.bottom)
  const spot = (p: Price) => ({ x: x(Date.parse(p.at)), y: y(p.price) })
  const chosen = (p: Price) => !supplier || p.supplier === supplier
  const front = prices.filter(chosen)
  const dates = Array.from({ length: width < 500 ? 3 : 5 }, (_, i, all = width < 500 ? 3 : 5) => start + ((now - start) * i) / (all - 1))

  const find = (event: PointerEvent<SVGSVGElement>) => {
    const box = event.currentTarget.getBoundingClientRect()
    const far = (p: Price) => Math.hypot(spot(p).x - (event.clientX - box.left), spot(p).y - (event.clientY - box.top))
    const best = front.reduce<Price | null>((a, p) => (a === null || far(p) < far(a) ? p : a), null)
    setNear(best && far(best) < 40 ? best : null)
  }

  // Time runs from left to right in both languages, like the numbers.
  return (
    <div ref={frame} dir="ltr" className="relative border-y border-line bg-sheet">
      {width === 0 ? <div style={{ height }} /> : (
        <svg width={width} height={height} role="img" aria-label={t('chartLabel')} className="block touch-pan-y" onPointerMove={find} onPointerDown={find} onPointerLeave={() => setNear(null)}>
          {market && <rect x={x(Math.max(start, now - market.days * dayMs))} y={y(market.median * 1.1)} width={x(now) - x(Math.max(start, now - market.days * dayMs))} height={y(market.median * 0.9) - y(market.median * 1.1)} className="fill-line opacity-60" />}
          {ticks(low, high).map((v) => (
            <g key={v}>
              <line x1={pad.left} x2={width - pad.right} y1={y(v)} y2={y(v)} className="stroke-line" />
              <text x={pad.left - 8} y={y(v)} dy="0.32em" textAnchor="end" className="fill-soft text-xs">{number(v)}</text>
            </g>
          ))}
          {dates.map((d, i) => <text key={d} x={x(d)} y={height - 10} textAnchor={i === 0 ? 'start' : i === dates.length - 1 ? 'end' : 'middle'} className="fill-soft text-xs">{shortDay(d)}</text>)}
          {market && <line x1={x(Math.max(start, now - market.days * dayMs))} x2={x(now)} y1={y(market.median)} y2={y(market.median)} className="stroke-ink" strokeWidth={2} strokeDasharray="6 4" />}
          {prices.filter((p) => !chosen(p)).map((p) => <circle key={p.requestId + p.supplier} cx={spot(p).x} cy={spot(p).y} r={4} className="fill-edge opacity-40" />)}
          {supplier && <polyline points={front.map((p) => `${spot(p).x},${spot(p).y}`).join(' ')} fill="none" className="stroke-ink" strokeWidth={2} strokeLinejoin="round" />}
          {front.map((p) => <circle key={p.requestId + p.supplier} cx={spot(p).x} cy={spot(p).y} r={p === near ? 7 : 5} className="fill-ink stroke-sheet" strokeWidth={2} />)}
        </svg>
      )}
      {near && (
        <div className="pointer-events-none absolute z-10 w-max max-w-60 rounded-md border border-edge bg-sheet px-3 py-2 text-sm"
          style={{ top: Math.max(4, spot(near).y - 76), ...(spot(near).x > width / 2 ? { right: width - spot(near).x + 12 } : { left: spot(near).x + 12 }) }}>
          <p className="font-semibold" dir="auto">{money(near.price)}</p><p><bdi>{near.supplier}</bdi></p><p className="text-soft" dir="auto">{moment(near.at)}</p>
        </div>
      )}
    </div>
  )
}
