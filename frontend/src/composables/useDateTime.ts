/**
 * Formats an ISO-8601 UTC datetime for display in the map UI using the
 * European day-first convention (dd.MM.yyyy HH:mm). Falls back to the raw
 * string if parsing fails.
 */
export function formatDateTimeEU(iso: string): string {
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) {
    return iso
  }
  const dd = String(d.getDate()).padStart(2, '0')
  const mm = String(d.getMonth() + 1).padStart(2, '0')
  const yyyy = d.getFullYear()
  const hh = String(d.getHours()).padStart(2, '0')
  const min = String(d.getMinutes()).padStart(2, '0')
  return `${dd}.${mm}.${yyyy} ${hh}:${min}`
}

/** Date part of {@link formatDateTimeEU}: dd.MM.yyyy. */
export function formatDateEU(iso: string): string {
  const d = new Date(iso)
  if (Number.isNaN(d.getTime())) {
    return iso
  }
  const dd = String(d.getDate()).padStart(2, '0')
  const mm = String(d.getMonth() + 1).padStart(2, '0')
  return `${dd}.${mm}.${d.getFullYear()}`
}

/** An ISO day (`yyyy-MM-dd`) as dd.MM.yyyy; anything else as an empty string. */
export function formatIsoDay(day: string): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day)
  return m ? `${m[3]}.${m[2]}.${m[1]}` : ''
}

/**
 * Reads a day typed day-first (5.3.2026, 05. 03. 2026, 5/3/2026) into `yyyy-MM-dd`.
 * Null when it is not an existing day with a four-digit year.
 */
export function parseDayEU(text: string): string | null {
  const m = /^\s*(\d{1,2})\s*[./-]\s*(\d{1,2})\s*[./-]\s*(\d{4})\s*$/.exec(text)
  if (!m) return null
  const [d, mo, y] = [Number(m[1]), Number(m[2]), Number(m[3])]
  const date = new Date(Date.UTC(y, mo - 1, d))
  if (y < 1000 || date.getUTCMonth() !== mo - 1 || date.getUTCDate() !== d) return null
  return date.toISOString().slice(0, 10)
}

/** Reads a 24-hour time (8:05, 08.05, 0805) into `HH:mm`; null when it is not a time. */
export function parseTime24(text: string): string | null {
  const m = /^\s*(\d{1,2})\s*[:.]\s*(\d{2})\s*$/.exec(text) ?? /^\s*(\d{2})(\d{2})\s*$/.exec(text)
  if (!m || Number(m[1]) > 23 || Number(m[2]) > 59) return null
  return `${m[1]!.padStart(2, '0')}:${m[2]}`
}

/**
 * Converts a local date and time without a time zone (`yyyy-MM-ddTHH:mm`) into the ISO-8601 UTC string the backend
 * expects. Returns null if the input is empty.
 */
export function localDateTimeToUtcIso(value: string): string | null {
  if (!value) return null
  const d = new Date(value)
  if (Number.isNaN(d.getTime())) return null
  return d.toISOString()
}
