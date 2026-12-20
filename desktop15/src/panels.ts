export const tabs = ['Стримы', 'Эффекты', 'Звук', 'Пресеты', 'Моменты', 'Чат', 'Комментарии'] as const
export type Panel = (typeof tabs)[number] | null
export const togglePanel = (visible: Panel, target: Panel): Panel => (visible === target ? null : target)
export function communityFor(panel: Panel) {
  return panel === 'Чат' ? 'chat' : panel === 'Комментарии' ? 'comments' : ''
}
export function geometry(width: number, preferred: number, mode: string) {
  const size = Math.max(254, Math.min(preferred, Math.max(254, width - 488), 428))
  return { size, overlay: mode === 'overlay' || (mode !== 'side' && width < 975) }
}
