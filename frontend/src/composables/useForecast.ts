import type { CaseForecastDto } from '@/types/api'

/** Turns the shares of a forecast into short statements, and says so when there is no pattern. */

const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun']

function best(shares: number[], count: number): { bins: number[]; share: number } {
  const bins = shares
    .map((s, i) => [s, i] as const)
    .sort((a, b) => b[0] - a[0] || a[1] - b[1])
    .slice(0, count)
    .map(([, i]) => i)
    .sort((a, b) => a - b)
  return { bins, share: bins.reduce((sum, i) => sum + shares[i]!, 0) }
}

const two = (h: number) => String(h).padStart(2, '0')

/** The 3 most likely hours, or null when together they are less than twice an even spread. */
export function likelyHours(f: CaseForecastDto): { text: string; share: number } | null {
  if (f.hours.length !== 24) return null
  const { bins, share } = best(f.hours, 3)
  if (share < 0.25) return null
  const ranges: [number, number][] = []
  for (const h of bins) {
    const last = ranges.at(-1)
    if (last && last[1] === h - 1) last[1] = h
    else ranges.push([h, h])
  }
  return { text: ranges.map(([a, b]) => `${two(a)}:00–${two(b)}:59`).join(', '), share }
}

/** The 2 most likely weekdays, or null when together they are less than 1.5 times an even spread. */
export function likelyWeekdays(f: CaseForecastDto): { text: string; share: number } | null {
  if (f.weekdays.length !== 7) return null
  const { bins, share } = best(f.weekdays, 2)
  return share < 0.43 ? null : { text: bins.map((d) => WEEKDAYS[d]).join(', '), share }
}

export function percent(p: number): string {
  if (p > 0 && p < 0.01) return 'under 1 %'
  if (p < 1 && p > 0.99) return 'over 99 %'
  return `${Math.round(p * 100)} %`
}

export function radiusText(km: number): string {
  return km < 1 ? `${Math.max(50, Math.round((km * 1000) / 50) * 50)} m` : `${km.toFixed(1)} km`
}
