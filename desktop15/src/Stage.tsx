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
  Columns2,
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

export type Dock = { id: string; ready: boolean; mini: boolean; full: boolean; toggle?: number }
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
  const [wide, setWide] = useState(false)
  const [tab, setTab] = useState('Стримы')
  const [tools, updateTools] = useState<Tools>()
  const community = tools?.id === dock.id ? tools.community : ''
  useLayoutEffect(() => {
    if (community) setWide(true)
  }, [community])
  function hideCommunity() {
    if (community) send('hideCommunity')
  }
  const showTools = tab !== 'Стримы'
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
      else updateTools(state)
    }
    window.addEventListener('tracker-tools', receive)
    return () => window.removeEventListener('tracker-tools', receive)
  }, [error])
  useLayoutEffect(() => {
    if (dock.ready) send('sync')
  }, [dock.ready, dock.id])
  useLayoutEffect(() => {
    if (dock.toggle) {
      hideCommunity()
      setWide(false)
      setTab((t) => (t === 'Эффекты' ? 'Стримы' : 'Эффекты'))
    }
  }, [dock.toggle])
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
  const mini = dock.mini && !dock.full
  useLayoutEffect(() => {
    if (!dock.ready) return
    let disposed = false,
      frame = 0,
      last = ''
    function measure() {
      if (disposed || !target.current) return
      const { x, y, width, height } = target.current.getBoundingClientRect()
      const bounds = [x, y, width, height].map((v) => Math.max(0, Math.round(v * devicePixelRatio)))
      if (last !== bounds.join()) {
        last = bounds.join()
        void control('area', { bounds }).catch((e) => {
          if (!disposed) error(String(e))
        })
      }
    }
    const observer = new ResizeObserver(measure)
    observer.observe(target.current!)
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
  }, [dock.ready, dock.full, mini, wide, tab, dock.id, error])
  return (
    <div
      className={
        'stage ' +
        (mini ? 'floating ' : dock.full ? 'fullscreen ' : '') +
        (wide ? 'wide ' : '') +
        (showTools ? 'withTools' : '')
      }
      data-ready={dock.ready}
    >
      <div className="cinema">
        {!dock.full && (
          <div className="stagebar">
            {!mini && (
              <button title="Вернуться" onClick={close}>
                <ArrowLeft />
              </button>
            )}
            <div className="playing">
              <span>
                <AudioLines /> СЕЙЧАС В ПЛЕЕРЕ
              </span>
              <strong title={selected?.title}>{selected?.title}</strong>
            </div>

            {!mini && (
              <>
                <button
                  title="Предыдущий стрим"
                  disabled={!dock.ready || idx <= 0}
                  onClick={() => play(sequence[idx - 1].id)}
                >
                  <ChevronLeft />
                </button>
                <button
                  title="Следующий стрим"
                  disabled={!dock.ready || idx < 0 || idx === sequence.length - 1}
                  onClick={() => play(sequence[idx + 1].id)}
                >
                  <ChevronRight />
                </button>
                <button
                  title="Список стримов"
                  aria-pressed={!wide && !showTools}
                  onClick={() => {
                    hideCommunity()
                    setTab('Стримы')
                    setWide(!wide && !showTools)
                  }}
                >
                  <Columns2 />
                </button>
              </>
            )}
            <button title={mini ? 'Развернуть' : 'Мини-плеер'} onClick={() => minimize(!mini)}>
              {mini ? <Maximize2 /> : <PictureInPicture2 />}
            </button>
            {mini && (
              <button title="Закрыть плеер" onClick={close}>
                <X />
              </button>
            )}
          </div>
        )}
        {!mini && !dock.full && (
          <div className="toolTabs">
            {['Стримы', 'Эффекты', 'Звук', 'Пресеты', 'Моменты'].map((t) => (
              <button
                key={t}
                aria-pressed={tab === t && !wide}
                onClick={() => {
                  hideCommunity()
                  setWide(!wide && tab === t)
                  setTab(t)
                }}
              >
                {t}
              </button>
            ))}
            <button
              disabled={!dock.ready}
              onClick={() => {
                setWide(community !== 'chat')
                send('ToggleChatDockButton')
              }}
            >
              Чат
            </button>
            <button
              disabled={!dock.ready}
              onClick={() => {
                setWide(community !== 'comments')
                send('ToggleCommentsDockButton')
              }}
            >
              Комментарии
            </button>
            {tools?.queued && <button onClick={() => send('StopQueueButton')}>Остановить очередь</button>}
          </div>
        )}
        <div className="viewport" ref={target}>
          {!dock.ready && <LoaderCircle className="spin" />}
        </div>
      </div>
      {!mini && !dock.full && !wide && showTools && (
        <div className="toolPanel">
          <div className="detailbar">
            <h2>{tab}</h2>
            <button title="Вернуться к стримам" onClick={() => setTab('Стримы')}>
              <X />
            </button>
          </div>
          {dock.ready && tools?.id === dock.id ? (
            <PlayerTools tab={tab} data={tools} key={dock.id} send={send} />
          ) : (
            <LoaderCircle className="spin" />
          )}
        </div>
      )}
      {!mini && !dock.full && !wide && !showTools && (
        <div className="playlist">
          <div className="row">
            <h2>Стримы</h2>
            <b>{items.length}</b>
          </div>
          <label className="search">
            <Search />
            <input placeholder="Поиск в списке" value={query} onChange={(e) => search(e.target.value)} />
            {query && (
              <button title="Сбросить" onClick={() => search('')}>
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
              <button key={name} title={name} aria-pressed={mode === name} onClick={() => setMode(name)}>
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
                  <em>{v.id === dock.id ? 'Сейчас в плеере' : v.seconds ? clock(v.seconds) : 'С начала'}</em>
                </span>
              </button>
            ))}
            {!items.length && <p>Здесь пока нет стримов</p>}
          </div>
        </div>
      )}
    </div>
  )
}
