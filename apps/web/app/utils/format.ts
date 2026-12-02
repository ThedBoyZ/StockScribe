const baht = new Intl.NumberFormat('th-TH', { style: 'currency', currency: 'THB', maximumFractionDigits: 2, minimumFractionDigits: 0 })

/** 4200 → "฿4,200" · 4494.5 → "฿4,494.5" (api-spec: the API sends numbers, the screen formats). */
export function formatBaht(amount: number): string {
  return baht.format(amount)
}

/** Today in Bangkok, e.g. "พฤ. 20 พ.ย. 2026" (Gregorian year, as in the designs). */
export function todayInBangkok(): string {
  return new Intl.DateTimeFormat('th-TH-u-ca-gregory', {
    timeZone: 'Asia/Bangkok',
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  }).format(new Date())
}

const thaiShortDate = new Intl.DateTimeFormat('th-TH-u-ca-gregory', { timeZone: 'Asia/Bangkok', day: 'numeric', month: 'short' })
const thaiDateTime = new Intl.DateTimeFormat('th-TH-u-ca-gregory', {
  timeZone: 'Asia/Bangkok', day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit',
})

/** "2026-12-09" → "9 ธ.ค." */
export function formatShortDate(isoDate: string): string {
  return thaiShortDate.format(new Date(`${isoDate}T00:00:00+07:00`))
}

/** ISO timestamp → "2 ธ.ค. 2026 09:52" (Bangkok). */
export function formatDateTime(iso: string): string {
  return thaiDateTime.format(new Date(iso))
}

/** Time left until `iso`: "2 วัน 14 ชม." · "20 ชม. 14 นาที" · null when already past. */
export function timeLeft(iso: string | null, now: Date = new Date()): string | null {
  if (!iso) return null
  const minutes = Math.floor((new Date(iso).getTime() - now.getTime()) / 60_000)
  if (minutes <= 0) return null
  const days = Math.floor(minutes / 1440)
  const hours = Math.floor((minutes % 1440) / 60)
  return days > 0 ? `${days} วัน ${hours} ชม.` : `${hours} ชม. ${minutes % 60} นาที`
}

/** Bangkok calendar date `plusDays` from today as yyyy-MM-dd (value for <input type="date">). */
export function bangkokDate(plusDays = 0): string {
  return new Date(Date.now() + 7 * 3_600_000 + plusDays * 86_400_000).toISOString().slice(0, 10)
}

/** Message from an RFC 9457 ProblemDetails error thrown by $fetch, or a fallback. */
export function problemTitle(error: unknown, fallback: string): string {
  const data = (error as { data?: { title?: string } } | null)?.data
  return typeof data?.title === 'string' && data.title.length > 0 ? data.title : fallback
}
