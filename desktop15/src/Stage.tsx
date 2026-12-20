import { useText } from './language'
import { tabs, togglePanel, communityFor, geometry, type Panel } from './panels'
import { editable, defaults, fromCode, canonical, prettyKey } from './keys'
import {
  SlidersHorizontal,
  Layers,
  Bookmark,
  MessageSquare,
  MessagesSquare,
  PanelRight,
  PanelsTopLeft,
  RotateCcw,
  PanelRightOpen,
  RefreshCw,
  MonitorPlay,
} from 'lucide-react'
import { PlayerTools, type Tools } from './PlayerTools'
import { useState, useRef, useLayoutEffect } from 'react'
import { invoke } from '@tauri-apps/api/core'
import {
  ArrowLeft,
  ChevronLeft,
  ChevronRight,
  Maximize2,
  PictureInPicture2,
  Search,
  X,
  UserRound,
  AudioLines,
  LoaderCircle,
  Star,
  ListVideo,
  History,
  LibraryBig,
} from 'lucide-react'
import { clock, matching, resume, type Video } from './model.ts'

export function control(kind: string, fields: Record<string, unknown> = {}) {
  return invoke<boolean>('surface', { control: { kind, ...fields } })
}

function physicalBounds(element: Element) {
  const { left, top, right, bottom } = element.getBoundingClientRect()
  const px = (value: number) => Math.max(0, Math.round(value * devicePixelRatio))
  const x = px(left)
  const y = px(top)
  return [x, y, px(right) - x, px(bottom) - y]
}

export type Dock = {
  id: string
  ready: boolean
  mini: boolean
  full: boolean
  toggle?: number
  action?: 'togglePanel' | 'Чат' | 'Комментарии' | 'Моменты'
  capture?: number
}
type Props = {
  dock: Dock
  videos: Video[]
  queue: Video[]
  play: (id: string) => void
  close: () => void
  minimize: (mini: boolean) => void
  error: (message: string) => void
}
export function Stage({ dock, videos, queue, play, close, minimize, error }: Props) {
  const tr = useText()
  // Select the correct panel before layout is measured, including the first fullscreen frame.
  const [windowPanel, setWindowPanel] = useState<Panel>(() => (window.innerWidth < 1060 ? null : 'Стримы'))
  const [fullPanel, setFullPanel] = useState<Panel>(null)
  const panel = dock.full ? fullPanel : windowPanel
  const setPanel = dock.full ? setFullPanel : setWindowPanel
  useLayoutEffect(() => {
    if (!dock.full) setFullPanel(null)
  }, [dock.full])
  const lastPanel = useRef<NonNullable<Panel>>('Эффекты')
  const [capture, captureTime] = useState<{ seconds: number; seq: number }>()
  useLayoutEffect(() => {
    captureTime(undefined)
  }, [dock.id])
  useLayoutEffect(() => {
    if (panel) lastPanel.current = panel
    if (panel !== 'Моменты') captureTime(undefined)
  }, [panel])
  const [tools, updateTools] = useState<Tools>()
  const data = tools?.id === dock.id ? tools : undefined
  // The host can accept size and panel commands before the video is visible.
  const loading = !dock.ready || !data || data.loading
  const mini = dock.mini && !dock.full
  const tab = mini ? null : panel
  const community = communityFor(tab)
  function getPreference(key: string) {
    try {
      return localStorage.getItem(key)
    } catch {
      return null
    }
  }
  const [layout, changeLayout] = useState(() => getPreference('jdbd.layoutMode') || 'auto')
  const [preferred, changeWidth] = useState(() => {
    const saved = Number(getPreference('jdbd.panelWidth'))
    return Number.isFinite(saved) && saved > 0 ? saved : 354
  })
  const [width, measureWidth] = useState(window.innerWidth)
  const stage = useRef<HTMLDivElement>(null)
  const nativePane = useRef<HTMLDivElement>(null)
  const edgeButton = useRef<HTMLButtonElement>(null)
  const areaQueue = useRef(Promise.resolve())
  const { size, overlay } = geometry(width, preferred, layout)
  const binds = data?.binds ?? defaults
  function select(target: Panel) {
    setPanel((current) => togglePanel(current, target))
  }
  function toggleVisibility() {
    const restore = lastPanel.current
    setPanel((current) => (current ? null : restore))
  }
  function panelHint(label: string) {
    const key = binds.HideEffectsPanelBind
    return tr(label) + (key ? ' · ' + prettyKey(key) : '')
  }
  function resizePanel(v: number) {
    const value = geometry(width, v, layout).size
    changeWidth(value)
    try {
      localStorage.setItem('jdbd.panelWidth', String(value))
    } catch {}
  }
  useLayoutEffect(() => {
    const observer = new ResizeObserver(([entry]) => measureWidth(entry.contentRect.width))
    observer.observe(stage.current!)
    return () => observer.disconnect()
  }, [])
  function send(name: string, value?: number, text?: string) {
    void control('tool', { name, value, text })
      .then((ok) => {
        if (!ok) error('Плеер недоступен')
      })
      .catch((e) => error(String(e)))
  }
  useLayoutEffect(() => {
    function receive(event: Event) {
      const state = (event as CustomEvent<Tools & { error?: boolean }>).detail
      if (state.error) error('Не удалось применить действие в плеере.')
      else if (state.id === dock.id) updateTools(state)
    }
    window.addEventListener('tracker-tools', receive)
    return () => window.removeEventListener('tracker-tools', receive)
  }, [error, dock.id])
  useLayoutEffect(() => {
    if (dock.ready) send('sync')
  }, [dock.ready, dock.id])
  useLayoutEffect(() => {
    if (dock.action === 'Моменты' && dock.capture !== undefined) {
      captureTime({ seconds: dock.capture, seq: dock.toggle ?? 0 })
      setPanel('Моменты')
    } else if (dock.action === 'togglePanel') toggleVisibility()
    else if (dock.action) select(dock.action)
  }, [dock.toggle])
  useLayoutEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (mini || e.defaultPrevented || editable(e)) return
      if (e.code === 'Escape') {
        if (tab) setPanel(null)
        else if (dock.full) send('exitFull')
        return
      }
      const code = fromCode(e.code)
      const action = Object.keys(binds).find((k) => canonical(binds[k]) === code)
      if (!code || (!action && code !== 'M')) return
      e.preventDefault()
      if (e.repeat || !dock.ready) return
      if (action === 'HideEffectsPanelBind') toggleVisibility()
      else if (action === 'ToggleChatBind') select('Чат')
      else if (action === 'ToggleCommentsBind') select('Комментарии')
      else send('bind', 0, code)
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  }, [mini, tab, dock.full, dock.ready, binds])
  useLayoutEffect(() => {
    if (dock.ready) send('community', 0, community)
  }, [community, dock.ready, dock.id])
  const [query, search] = useState('')
  const [mode, setMode] = useState('Все')
  const target = useRef<HTMLDivElement>(null)
  const selected = videos.find((v) => v.id === dock.id)
  const pool =
    mode === 'Недавние'
      ? resume(videos)
      : mode === 'Очередь'
        ? queue
        : mode === 'Избранное'
          ? videos.filter((v) => v.favorite)
          : videos
  const items = pool.filter((v) => matching(v.title, query))
  const sequence = pool.some((v) => v.id === dock.id) ? pool : videos
  const idx = sequence.findIndex((v) => v.id === dock.id)

  useLayoutEffect(() => {
    if (!dock.ready) return
    let disposed = false,
      frame = 0,
      last = ''
    function measure() {
      if (disposed || !target.current) return
      const bounds = physicalBounds(target.current)
      const pane = nativePane.current && physicalBounds(nativePane.current)
      const edge = edgeButton.current && physicalBounds(edgeButton.current)
      const crop =
        overlay && tab
          ? Math.round(
              (size * devicePixelRatio * (stage.current?.getBoundingClientRect().width ?? 1)) /
                (stage.current?.offsetWidth || 1),
            )
          : 0
      const area = { bounds, pane, crop, edge }
      const current = JSON.stringify(area)
      if (last === current) return
      last = current
      // Only one resize may be in flight. Drop superseded measurements during a transition.
      areaQueue.current = areaQueue.current
        .then(async () => {
          if (disposed || last !== current) return
          const ok = await control('area', area)
          if (!ok && !disposed) error('Плеер недоступен')
        })
        .catch((e) => {
          if (!disposed) error(String(e))
        })
    }
    const observer = new ResizeObserver(measure)
    observer.observe(target.current!)
    if (nativePane.current) observer.observe(nativePane.current)
    if (edgeButton.current) observer.observe(edgeButton.current)
    const resize = () => {
      cancelAnimationFrame(frame)
      frame = requestAnimationFrame(measure)
    }
    window.addEventListener('resize', resize)
    document.addEventListener('transitionend', resize)
    measure()
    return () => {
      disposed = true
      observer.disconnect()
      window.removeEventListener('resize', resize)
      document.removeEventListener('transitionend', resize)
      cancelAnimationFrame(frame)
    }
  }, [dock.ready, dock.full, mini, overlay, size, tab, dock.id, error])
  const icons = [ListVideo, SlidersHorizontal, AudioLines, Layers, Bookmark, MessagesSquare, MessageSquare]
  const Icon = icons[tabs.indexOf(tab ?? 'Стримы')]
  const active = data?.flags.filter(Boolean).length ?? 0
  return (
    <div
      ref={stage}
      className={
        'stage ' +
        (mini ? 'floating ' : dock.full ? 'fullscreen ' : '') +
        (tab ? 'hasPanel ' : 'wide ') +
        (overlay ? 'overlay ' : '') +
        (tab && tab !== 'Стримы' ? 'withTools' : '')
      }
      style={{ '--pane': size + 'px' } as React.CSSProperties}
      data-ready={dock.ready}
    >
      <div className="cinema">
        {!dock.full && (
          <div className="stagebar">
            {!mini && (
              <button title={tr('Вернуться')} onClick={close}>
                <ArrowLeft />
              </button>
            )}
            <div className="playing">
              <span>
                <AudioLines />
                JOKERDBD
              </span>
              <strong title={selected?.title}>{selected?.title}</strong>
            </div>
            {!mini && (
              <>
                <button
                  title={tr(data?.interaction ? 'Вернуться к видео' : 'Войти в YouTube')}
                  disabled={!dock.ready}
                  onClick={() => send(data?.interaction ? 'returnVideo' : 'signin')}
                >
                  {data?.interaction ? <MonitorPlay /> : <UserRound />}
                </button>
                <button
                  title={tr('Предыдущий стрим')}
                  disabled={!dock.ready || idx <= 0}
                  onClick={() => play(sequence[idx - 1].id)}
                >
                  <ChevronLeft />
                </button>
                <button
                  title={tr('Следующий стрим')}
                  disabled={!dock.ready || idx < 0 || idx === sequence.length - 1}
                  onClick={() => play(sequence[idx + 1].id)}
                >
                  <ChevronRight />
                </button>
              </>
            )}
            <button title={tr(mini ? 'Развернуть' : 'Мини-плеер')} onClick={() => minimize(!mini)}>
              {mini ? <Maximize2 /> : <PictureInPicture2 />}
            </button>
            {mini && (
              <button title={tr('Закрыть плеер')} onClick={close}>
                <X />
              </button>
            )}
          </div>
        )}
        <div className="viewport" ref={target} aria-busy={loading}>
          {loading && (
            <div className="videoLoading" role="status">
              <LoaderCircle className="spin" aria-hidden="true" />
              {tr('Открываем…')}
            </div>
          )}
        </div>
        {!mini && (!dock.full || tab) && (
          <div className="toolTabs">
            {tabs.map((t, i) => {
              const Symbol = icons[i]
              const k = t === 'Чат' ? binds.ToggleChatBind : t === 'Комментарии' ? binds.ToggleCommentsBind : ''
              return (
                <button
                  key={t}
                  aria-label={tr(t)}
                  title={tr(t) + (k ? ' · ' + prettyKey(k) : '')}
                  aria-pressed={tab === t}
                  onClick={() => select(t)}
                >
                  <Symbol />
                  <span>{tr(t)}</span>
                </button>
              )
            })}
            {data?.queued && (
              <button title={tr('Остановить очередь')} onClick={() => send('StopQueueButton')}>
                <X />
                <span>{tr('Стоп')}</span>
              </button>
            )}
            {dock.full && (
              <button title={tr('Выйти из полного экрана')} onClick={() => send('exitFull')}>
                <MonitorPlay />
              </button>
            )}
          </div>
        )}
        {dock.full && !tab && (
          <button ref={edgeButton} className="edgeTools" title={panelHint('Открыть панель')} onClick={toggleVisibility}>
            <PanelRightOpen />
          </button>
        )}
      </div>
      {tab && (
        <div className={'sidePane ' + (tab === 'Стримы' ? 'playlist' : 'toolPanel')}>
          <div
            className="splitHandle"
            role="separator"
            aria-label={tr('Ширина панели')}
            tabIndex={0}
            aria-orientation="vertical"
            aria-valuenow={size}
            onPointerDown={(e) => e.currentTarget.setPointerCapture(e.pointerId)}
            onPointerMove={(e) => {
              if (e.currentTarget.hasPointerCapture(e.pointerId) && stage.current)
                resizePanel(
                  ((stage.current.getBoundingClientRect().right - e.clientX) * stage.current.offsetWidth) /
                    stage.current.getBoundingClientRect().width,
                )
            }}
            onKeyDown={(e) => {
              if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
                e.preventDefault()
                resizePanel(size + (e.key === 'ArrowLeft' ? 12 : -12))
              }
            }}
            onDoubleClick={() => resizePanel(354)}
          />
          <div className="paneHeader">
            <Icon />
            <h2>{tr(tab)}</h2>
            {tab === 'Стримы' && <b>{items.length}</b>}
            {community && (
              <button title={tr('Перезагрузить')} onClick={() => send('reloadCommunity')}>
                <RefreshCw />
              </button>
            )}
            <button
              title={tr(overlay ? 'Закрепить сбоку' : 'Поверх видео')}
              aria-pressed={overlay}
              onClick={() => {
                const mode = overlay ? 'side' : 'overlay'
                changeLayout(mode)
                try {
                  localStorage.setItem('jdbd.layoutMode', mode)
                } catch {}
              }}
            >
              {overlay ? <PanelsTopLeft /> : <PanelRight />}
            </button>
            <button title={panelHint('Закрыть панель')} onClick={() => setPanel(null)}>
              <X />
            </button>
          </div>
          {community ? (
            <div className="nativePane" ref={nativePane}>
              <LoaderCircle className="spin" />
            </div>
          ) : tab !== 'Стримы' ? (
            <>
              {dock.ready && data && (tab === 'Эффекты' || tab === 'Звук' || tab === 'Пресеты') && (
                <div className="effectStatus">
                  {tab === 'Эффекты' && (
                    <span>
                      {tr('Включено')}{' '}
                      <b>
                        {active} {tr('из')} {data.flags.length}
                      </b>
                    </span>
                  )}
                  <button onClick={() => send('ResetEffectsButton')}>
                    <RotateCcw />
                    {tr('Сбросить эффекты и звук')}
                  </button>
                </div>
              )}
              {dock.ready && data ? (
                <PlayerTools
                  tab={tab}
                  data={data}
                  key={dock.id}
                  send={send}
                  capture={capture}
                  clear={() => captureTime(undefined)}
                />
              ) : (
                <LoaderCircle className="spin" />
              )}
            </>
          ) : (
            <>
              <label className="search">
                <Search />
                <input
                  placeholder={tr('Поиск в списке')}
                  value={query}
                  onChange={(e) => search(e.target.value)}
                />
                {query && (
                  <button title={tr('Сбросить')} onClick={() => search('')}>
                    <X />
                  </button>
                )}
              </label>
              <div className="sources">
                {(
                  [
                    ['Все', LibraryBig],
                    ['Недавние', History],
                    ['Избранное', Star],
                    ['Очередь', ListVideo],
                  ] as const
                ).map(([name, Icon]) => (
                  <button
                    key={name}
                    title={tr(name)}
                    aria-pressed={mode === name}
                    onClick={() => setMode(name)}
                  >
                    <Icon />
                  </button>
                ))}
              </div>
              <div key={mode + query} className="tracks">
                {items.map((v) => (
                  <button
                    key={v.id}
                    className="track"
                    disabled={!dock.ready}
                    aria-current={v.id === dock.id}
                    onClick={() => play(v.id)}
                    title={v.title}
                  >
                    <span className="still">
                      <img
                        alt=""
                        loading="lazy"
                        src={'https://i.ytimg.com/vi/' + v.id + '/mqdefault.jpg'}
                        onError={(e) => (e.currentTarget.hidden = true)}
                      />
                      {v.id === dock.id && <AudioLines />}
                    </span>
                    <span>
                      <strong>{v.title}</strong>
                      <em>
                        {v.id === dock.id
                          ? tr('Сейчас в плеере')
                          : v.seconds
                            ? clock(v.seconds)
                            : tr('С начала')}
                      </em>
                    </span>
                  </button>
                ))}
                {!items.length && <p>{tr('Здесь пока нет стримов')}</p>}
              </div>
            </>
          )}
        </div>
      )}
    </div>
  )
}
