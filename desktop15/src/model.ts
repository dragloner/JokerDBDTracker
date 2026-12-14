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
  'snapshot' | 'play' | 'refresh' | 'favorite' | 'queue' | 'settings' | 'quests' | 'profile'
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
