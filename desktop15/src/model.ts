export type Video = {
  id: string
  title: string
  date: string
  seconds: number
  viewed: number
  favorite: boolean
}
export type Moment = { id: string; label: string; seconds: number; title: string }
export type Library = {
  details?: import('./Details').Progress | { options: import('./Details').Options } | null
  introSound: boolean
  claims?: number
  effectSessions?: number
  log?: string
  uiScale?: number
  autoCheck?: boolean
  language?: string
  videos: Video[]
  moments: Moment[]
  queue: string[] | null
  xp: number
  prestige: number
  watched: number
  days: number
  achievements: number
  incomplete: boolean
}
export type Action =
  | 'snapshot'
  | 'play'
  | 'refresh'
  | 'favorite'
  | 'queue'
  | 'settings'
  | 'quests'
  | 'profile'
  | 'logs'
  | 'clearlogs'
  | 'clearcache'
export type Page = 'home' | 'library' | 'favorites' | 'history' | 'queue' | 'moments' | 'profile' | 'settings'
export const clock = (s: number) =>
  [Math.floor(s / 3600), Math.floor(s / 60) % 60, Math.floor(s) % 60]
    .map((x) => String(x).padStart(2, '0'))
    .join(':')
export const resume = (videos: Video[]) =>
  videos.filter((v) => v.seconds > 60).sort((a, b) => b.viewed - a.viewed)
export function ordered(queue: string[], videos: Video[]) {
  const lookup = new Map(videos.map((v) => [v.id, v]))
  return [...new Set(queue)].flatMap((id) => lookup.get(id) ?? [])
}
export const matching = (value: string, q: string) =>
  value.toLocaleLowerCase('ru').includes(q.trim().toLocaleLowerCase('ru'))
export function loadQueue(text: string | null): string[] {
  try {
    const data: unknown = JSON.parse(text ?? '[]')
    return Array.isArray(data)
      ? [...new Set(data.filter((x) => typeof x === 'string' && /^[a-zA-Z0-9_-]{11}$/.test(x)))]
      : []
  } catch {
    return []
  }
}
export function orderedBy(videos: Video[], sort: string) {
  if (sort === 'Канал') return videos
  const direction = sort === 'Сначала ранние' ? 1 : -1
  return [...videos].sort((a, b) => {
    if (!a.viewed || !b.viewed) return Number(!!b.viewed) - Number(!!a.viewed)
    return (a.viewed - b.viewed) * direction
  })
}
export function parseClock(text: string) {
  const parts = text.trim().split(':')
  if (parts.length > 3 || parts.some((p, i) => !/^\d+$/.test(p) || (i > 0 && +p >= 60))) return null
  const seconds = parts.reduce((s, n) => 60 * s + Number(n), 0)
  return Number.isSafeInteger(seconds) && seconds <= 2147483647 ? seconds : null
}
