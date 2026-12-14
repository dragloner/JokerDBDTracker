import { ProgressView, SettingsView, type Options } from './Details'
import './details.css'
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { createRoot } from 'react-dom/client'
import { invoke } from '@tauri-apps/api/core'
import {
  House,
  Radio,
  LibraryBig,
  Star,
  Bookmark,
  ListVideo,
  History,
  CircleUserRound,
  Settings2,
  PanelLeft,
  Search,
  RefreshCw,
  Play,
  Clock3,
  ChevronRight,
  ChevronLeft,
  ListPlus,
  Check,
  X,
  LayoutGrid,
  List,
  Shuffle,
  ArrowUp,
  MonitorPlay,
  ArrowUpRight,
  LoaderCircle,
  Film,
  ChevronDown,
  type LucideIcon,
} from 'lucide-react'
import {
  clock,
  matching,
  ordered,
  resume,
  loadQueue,
  type Library,
  type Action,
  type Video,
  type Page,
} from './model.ts'
import PsiIntro from './PsiIntro'
import './theme.css'
import './obsidian.css'
import { Stage, control, type Dock } from './Stage'
const menus: [Page, string, LucideIcon][] = [
  ['home', 'Главная', House],
  ['library', 'Библиотека', LibraryBig],
  ['favorites', 'Избранное', Star],
  ['moments', 'Моменты', Bookmark],
  ['history', 'История', History],
  ['queue', 'Очередь', ListVideo],
  ['profile', 'Профиль', CircleUserRound],
  ['settings', 'Настройки', Settings2],
]
function preference(key: string, fallback = '') {
  try {
    return localStorage.getItem(key) ?? fallback
  } catch {
    return fallback
  }
}
function save(key: string, value: string) {
  try {
    localStorage.setItem(key, value)
  } catch {
    return false
  }
  return true
}
function Rail({ title, children, more }: { title: string; children: ReactNode; more?: () => void }) {
  const rail = useRef<HTMLDivElement>(null)
  const [edges, set] = useState([true, false])
  function update() {
    const el = rail.current!
    set([el.scrollLeft < 2, el.scrollLeft + el.clientWidth >= el.scrollWidth - 2])
  }
  useEffect(() => {
    const el = rail.current!
    const observer = new ResizeObserver(update)
    observer.observe(el)
    update()
    function wheel(e: WheelEvent) {
      if (e.ctrlKey || Math.abs(e.deltaX) >= Math.abs(e.deltaY)) return
      if (e.deltaY > 0 ? el.scrollLeft + el.clientWidth >= el.scrollWidth - 2 : el.scrollLeft < 2) return
      e.preventDefault()
      el.scrollLeft += e.deltaY * (e.deltaMode === 1 ? 32 : 1)
    }
    el.addEventListener('wheel', wheel, { passive: false })
    return () => {
      observer.disconnect()
      el.removeEventListener('wheel', wheel)
    }
  }, [children])
  return (
    <section>
      <div className="row">
        <h2>{title}</h2>
        {more && (
          <button className="link" onClick={more}>
            Все <ChevronRight />
          </button>
        )}
        <span className="grow" />
        {[-1, 1].map((dir, i) => (
          <button
            key={dir}
            className="arrow"
            disabled={edges[i]}
            aria-label={i ? 'Вперёд' : 'Назад'}
            onClick={() =>
              rail.current!.scrollBy({
                left: dir * rail.current!.clientWidth * 0.85,
                behavior: document.body.dataset.motion === 'off' ? 'instant' : 'smooth',
              })
            }
          >
            {i ? <ChevronRight /> : <ChevronLeft />}
          </button>
        ))}
      </div>
      <div className="rail" ref={rail} onScroll={update}>
        {children}
      </div>
    </section>
  )
}
function App() {
  const [data, setData] = useState<Library>()
  const [intro, showIntro] = useState(true)
  const [sound, setSound] = useState(preference('psiSound'))
  const soundOn = sound ? sound === 'on' : !!data?.introSound
  const toggleSound = () => {
    const v = soundOn ? 'off' : 'on'
    setSound(v)
    save('psiSound', v)
  }
  const finishIntro = useCallback(() => showIntro(false), [])
  const [page, setPage] = useState<Page>('home')
  const [busy, setBusy] = useState<Action>()
  const [error, setError] = useState('')
  const [query, search] = useState('')
  const [filter, setFilter] = useState('Все')
  const [compact, collapse] = useState(preference('compact') === 'yes')
  const [list, setList] = useState(preference('layout') === 'list')
  const [motion, setMotion] = useState(preference('motion', 'on'))
  const [queue, setQueue] = useState(() => loadQueue(preference('queue')))
  const [pick, setPick] = useState('')
  const screen = useRef<HTMLElement>(null)
  const input = useRef<HTMLInputElement>(null)
  const pending = useRef(false)
  const positions = useRef<Partial<Record<Page, number>>>({})
  function changeQueue(ids: string[]) {
    setQueue(ids)
    if (!save('queue', JSON.stringify(ids))) setError('Очередь доступна только до закрытия приложения.')
  }
  const [dock, setDock] = useState<Dock>()
  const closing = useRef(false)
  const viewing = !!dock
  const deferred = useRef<(() => void) | undefined>(undefined)
  function stop() {
    closing.current = true
    void control('stop').catch((e) => setError(String(e)))
  }
  function minimize(mini: boolean) {
    if (!viewing) return
    setDock((old) => old && { ...old, mini })
    void control(mini ? 'mini' : 'expand').catch((e) => setError(String(e)))
  }
  useEffect(() => {
    function receive(event: Event) {
      const signal = (event as CustomEvent<string>).detail
      if (closing.current) {
        void control('stop').catch(() => {})
        return
      }
      setDock((old) => {
        if (!old) return old
        if (signal === 'effects') return { ...old, toggle: (old.toggle ?? 0) + 1 }
        if (signal.startsWith('playing:')) return { ...old, id: signal.slice(8), ready: true }
        return { ...old, full: signal !== 'restore' }
      })
    }
    window.addEventListener('tracker-surface', receive)
    return () => window.removeEventListener('tracker-surface', receive)
  }, [])
  const [notice, setNotice] = useState('')
  async function run(Action: Action, Id?: string, Seconds?: number, Options?: Options, Claim?: string) {
    if (pending.current) {
      if (!dock || closing.current) return
      if (viewing && Action === 'play' && Id && Seconds === undefined) {
        minimize(false)
        if (dock.id === Id) return
        if (!dock.ready) return
        setDock((old) => old && { ...old, id: Id, ready: false, mini: false })
        try {
          if (!(await control('switch', { id: Id }))) throw new Error('Плеер завершил работу.')
        } catch (e) {
          setError(String(e))
          stop()
        }
        return
      }
      deferred.current = () => void run(Action, Id, Seconds, Options, Claim)
      stop()
      return
    }
    closing.current = false
    const interactive = Action === 'play' || Action === 'queue'
    setNotice('')
    if (interactive) {
      setDock({
        id: Id ?? ordered(queue, data!.videos)[0]?.id ?? '',
        ready: false,
        full: false,
        mini: false,
      })
    }
    pending.current = true
    setBusy(Action)
    setError('')
    try {
      const next = await invoke<Library>('tracker', {
        request: {
          Action,
          Options,
          Claim,
          Id,
          Seconds,
          Queue: Action === 'queue' ? ordered(queue, data!.videos).map((v) => v.id) : undefined,
        },
      })
      setData(next)
      if (Options) setNotice('Параметры сохранены')
      if (Claim && next.details && 'claimed' in next.details)
        setNotice(
          next.details.claimed
            ? 'Награда получена. Опыт начислен.'
            : 'Задание недоступно или награда уже получена.',
        )
      if (next.queue) changeQueue(next.queue)
      if (next.incomplete) setError('YouTube вернул часть каталога. Показаны сохранённые записи.')
    } catch (e) {
      setError(String(e))
    } finally {
      pending.current = false
      setBusy(undefined)
      if (interactive) setDock(undefined)
      const next = deferred.current
      deferred.current = undefined
      next?.()
    }
  }
  useEffect(() => {
    void run('snapshot')
  }, [])
  useEffect(() => {
    document.body.dataset.motion = motion
  }, [motion])
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.ctrlKey && e.code === 'KeyK') {
        e.preventDefault()
        input.current?.focus()
      }
      if (e.key === 'Escape') {
        search('')
        input.current?.blur()
      }
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  }, [])
  function browse() {
    if (viewing && !dock?.mini) minimize(true)
  }
  function go(p: Page) {
    browse()
    if (!query) positions.current[page] = screen.current?.scrollTop
    setPage(p)
    setNotice('')
    search('')
    requestAnimationFrame(() => screen.current?.scrollTo(0, positions.current[p] ?? 0))
  }
  const progress = data?.details && 'badges' in data.details ? data.details : undefined
  const options = data?.details && 'options' in data.details ? data.details.options : undefined
  useEffect(() => {
    if (!data || busy || error || query || dock) return
    if (page === 'profile' && !progress) void run('profile')
    if (page === 'settings' && !options) void run('settings')
  }, [page, data, busy, error, query, dock])
  const earned = progress?.badges.filter((b) => b.IsUnlocked).length
  const videos = data?.videos ?? []
  const numbers = new Map(videos.map((v, i) => [v.id, i + 1]))
  const history = videos.filter((v) => v.viewed || v.seconds).sort((a, b) => b.viewed - a.viewed)
  const recent = resume(videos)
  const hero = videos.find((v) => v.id === pick) ?? recent[0] ?? videos[0]
  const waiting = ordered(queue, videos)
  const searching = !!query.trim()
  const items = searching
    ? videos.filter((v) => matching(v.title, query))
    : page === 'queue'
      ? waiting
      : page === 'history'
        ? history
        : page === 'favorites'
          ? videos.filter((v) => v.favorite)
          : filter === 'Начатые'
            ? recent
            : filter === 'Новые'
              ? videos.filter((v) => !v.viewed && !v.seconds)
              : videos
  function actions(v: Video) {
    const queued = queue.includes(v.id)
    return (
      <>
        <button
          title={v.favorite ? 'Удалить из избранного' : 'В избранное'}
          aria-pressed={v.favorite}
          disabled={!!busy}
          onClick={() => run('favorite', v.id)}
        >
          <Star fill={v.favorite ? 'currentColor' : 'none'} />
        </button>
        <button
          title={queued ? 'Убрать из очереди' : 'В очередь'}
          aria-pressed={queued}
          disabled={busy === 'queue'}
          onClick={() => changeQueue(queued ? queue.filter((id) => id !== v.id) : [...queue, v.id])}
        >
          {queued ? <Check /> : <ListPlus />}
        </button>
      </>
    )
  }
  function card(v: Video, index: number) {
    return (
      <article key={v.id}>
        <button
          className="watch"
          onClick={() => run('play', v.id)}
          disabled={!!busy && !viewing}
          title={v.title}
        >
          <span className="thumb">
            <img
              loading="lazy"
              alt=""
              src={'https://i.ytimg.com/vi/' + v.id + '/mqdefault.jpg'}
              onError={(e) => (e.currentTarget.hidden = true)}
            />
            <span className="offline">
              <Film /> {String(numbers.get(v.id)).padStart(3, '0')}
            </span>
            <Play className="play" fill="white" />
            {v.seconds > 0 && <small>{clock(v.seconds)}</small>}
          </span>
          <span className="caption">
            <strong>{v.title}</strong>
            <em>{v.seconds > 0 ? 'Продолжить с ' + clock(v.seconds) : v.date || 'JokerDBD'}</em>
          </span>
        </button>
        <div className="actions">
          {actions(v)}
          {!searching && page === 'queue' && index > 0 && (
            <button
              title="Переместить выше"
              onClick={() => {
                const ids = waiting.map((x) => x.id)
                ;[ids[index - 1], ids[index]] = [ids[index], ids[index - 1]]
                changeQueue(ids)
              }}
            >
              <ArrowUp />
            </button>
          )}
        </div>
      </article>
    )
  }
  function nav([id, label, Icon]: (typeof menus)[number]) {
    return (
      <button
        key={id}
        title={label}
        aria-current={(!dock || dock.mini) && page === id && !searching ? 'page' : undefined}
        onClick={() => go(id)}
      >
        <Icon />
        <span>{label}</span>
        {id === 'queue' && waiting.length > 0 && <b>{waiting.length}</b>}
      </button>
    )
  }
  return (
    <>
      {intro && (
        <PsiIntro
          count={data?.videos.length}
          sound={soundOn}
          toggle={toggleSound}
          done={finishIntro}
          motion={motion === 'on' && !matchMedia('(prefers-reduced-motion: reduce)').matches}
        />
      )}
      <div
        inert={intro}
        className={
          'shell ' +
          (compact || (dock && !dock.mini) ? 'compact ' : '') +
          (dock && !dock.mini ? 'watching' : '')
        }
      >
        <aside>
          <div className="brand">
            <svg viewBox="0 0 36 36" aria-hidden>
              <path fill="currentColor" d="M7 3h26l-6 21q-2 9-12 9H3l3-7h9q4 0 5-4l3-12H4Z" />
              <path fill="#fff" d="M6 14h12l-2 7H3z" />
            </svg>
            <span>
              JOKER<span>DBD</span>
            </span>
          </div>
          <nav>
            {menus.slice(0, 6).map(nav)}
            <hr />
            {menus.slice(6).map(nav)}
          </nav>
          <footer>
            <span>Obsidian Blue</span>
            <b>1.5</b>
          </footer>
        </aside>
        <div className="workspace">
          <header>
            <button
              className="collapse"
              title="Боковая панель"
              onClick={() => {
                collapse(!compact)
                save('compact', compact ? 'no' : 'yes')
              }}
            >
              <PanelLeft />
            </button>
            <h1>
              {dock && !dock.mini ? 'Просмотр' : searching ? 'Поиск' : menus.find((m) => m[0] === page)?.[1]}
            </h1>
            <label className="search">
              <Search />
              <input
                placeholder="Найти стрим"
                ref={input}
                value={query}
                onChange={(e) => {
                  browse()
                  search(e.target.value)
                  screen.current?.scrollTo(0, 0)
                }}
              />
              {query ? (
                <button title="Очистить" onClick={() => search('')}>
                  <X />
                </button>
              ) : (
                <kbd>Ctrl K</kbd>
              )}
            </label>
            <button title="Обновить каталог" disabled={!!busy} onClick={() => run('refresh')}>
              <RefreshCw className={busy === 'refresh' ? 'spin' : ''} />
            </button>
            <button title="Открыть профиль" className="avatar" onClick={() => go('profile')} />
          </header>
          {error && (
            <div role="alert">
              {error}
              <button onClick={() => run('snapshot')}>Перечитать профиль</button>
              <button title="Закрыть" onClick={() => setError('')}>
                <X />
              </button>
            </div>
          )}
          {busy && !dock && (
            <div className="activity" role="status">
              <LoaderCircle className="spin" />
              {busy === 'refresh'
                ? 'Обновляем каталог…'
                : busy === 'snapshot'
                  ? 'Загружаем библиотеку…'
                  : 'Открываем…'}
            </div>
          )}
          {dock && (
            <Stage
              dock={dock}
              videos={videos}
              queue={waiting}
              play={(id) => run('play', id)}
              close={stop}
              minimize={minimize}
              error={setError}
            />
          )}
          <main ref={screen} inert={!!dock && !dock.mini}>
            <div className="page" key={searching ? 'search' : page}>
              {data &&
                (searching || ['library', 'favorites', 'queue', 'history'].includes(page) ? (
                  <>
                    <div className="row tools">
                      <h2>{items.length} записей</h2>
                      {!searching && page === 'library' && (
                        <label className="select">
                          <select
                            aria-label="Фильтр"
                            value={filter}
                            onChange={(e) => setFilter(e.target.value)}
                          >
                            {['Все', 'Начатые', 'Новые'].map((t) => (
                              <option key={t}>{t}</option>
                            ))}
                          </select>
                          <ChevronDown />
                        </label>
                      )}
                      {!searching && page === 'queue' && !!waiting.length && (
                        <button className="primary" onClick={() => run('queue')}>
                          <Play />
                          Смотреть очередь
                        </button>
                      )}
                      <span className="grow" />
                      <button
                        title="Сетка"
                        aria-pressed={!list}
                        onClick={() => {
                          setList(false)
                          save('layout', 'grid')
                        }}
                      >
                        <LayoutGrid />
                      </button>
                      <button
                        title="Список"
                        aria-pressed={list}
                        onClick={() => {
                          setList(true)
                          save('layout', 'list')
                        }}
                      >
                        <List />
                      </button>
                    </div>
                    <div className={list ? 'cards list' : 'cards'}>{items.map(card)}</div>
                    {!items.length && (
                      <p>{searching ? 'По этому запросу ничего не найдено.' : 'Здесь пока нет записей.'}</p>
                    )}
                  </>
                ) : page === 'home' ? (
                  hero ? (
                    <>
                      <div className="hero">
                        <div className="art" />
                        <div className="aurora" />
                        <div className="heroText">
                          <div className="eyebrow">
                            <MonitorPlay />
                            JOKERDBD <i /> DEAD BY DAYLIGHT
                          </div>
                          <h2 title={hero.title}>{hero.title}</h2>
                          <div className="meta">
                            <Clock3 />
                            {hero.seconds > 0
                              ? 'Остановились на ' + clock(hero.seconds)
                              : 'Смотреть с начала'}
                          </div>
                          <div className="row">
                            <button
                              className="primary"
                              disabled={!!busy && !viewing}
                              onClick={() => run('play', hero.id)}
                            >
                              <Play fill="currentColor" />
                              {hero.seconds > 0 ? 'Продолжить' : 'Смотреть'}
                            </button>
                            {actions(hero)}
                            <button
                              title="Случайный стрим"
                              onClick={() =>
                                setPick(
                                  videos[
                                    (videos.indexOf(hero) +
                                      1 +
                                      Math.floor(Math.random() * (videos.length - 1))) %
                                      videos.length
                                  ].id,
                                )
                              }
                            >
                              <Shuffle />
                            </button>
                          </div>
                        </div>
                      </div>
                      {recent.length > 0 && (
                        <Rail title="Продолжить просмотр" more={() => go('history')}>
                          {recent.map(card)}
                        </Rail>
                      )}
                      <Rail title="Недавно добавленные" more={() => go('library')}>
                        {videos.slice(0, 12).map(card)}
                      </Rail>
                      {!!waiting.length && (
                        <Rail title="В очереди" more={() => go('queue')}>
                          {waiting.map(card)}
                        </Rail>
                      )}
                    </>
                  ) : (
                    <div className="empty">
                      <Film />
                      <h2>Загрузите каталог стримов</h2>
                      <button className="primary" disabled={!!busy} onClick={() => run('refresh')}>
                        Загрузить с YouTube
                      </button>
                    </div>
                  )
                ) : page === 'moments' ? (
                  <>
                    {!data.moments.length && <p>Сохранённые в плеере моменты появятся здесь.</p>}
                    {data.moments.map((m, i) => (
                      <button
                        className="line"
                        key={i}
                        disabled={!videos.some((v) => v.id === m.id) || (!!busy && !viewing)}
                        onClick={() => run('play', m.id, m.seconds)}
                      >
                        <Bookmark />
                        <span>
                          {m.label || 'Момент'}
                          <em>{m.title}</em>
                        </span>
                        <b>{clock(m.seconds)}</b>
                        <Play />
                      </button>
                    ))}
                  </>
                ) : page === 'profile' ? (
                  <>
                    <div className="profileCover">
                      <div className="profileAvatar" />
                      <div>
                        <span className="eyebrow">JOKERDBD • ЛИЧНЫЙ ПРОФИЛЬ</span>
                        <h2>{data.xp.toLocaleString('ru')} XP</h2>
                        <p>
                          Престиж {data.prestige}{' '}
                          {progress && (
                            <>
                              · Уровень {progress.level} · До следующего уровня{' '}
                              {progress.remaining.toLocaleString('ru')} XP
                            </>
                          )}
                        </p>
                      </div>
                    </div>
                    <div className="stats">
                      {[
                        [progress?.streak ?? '—', 'Серия дней'],
                        [data.prestige, 'Престиж'],
                        [data.days, 'Дней просмотра'],
                        [clock(data.watched), 'Просмотрено'],
                        [earned ?? '—', 'Достижения'],
                        [history.length, 'Открыто стримов'],
                      ].map(([value, label]) => (
                        <div key={label}>
                          {value}
                          <em>{label}</em>
                        </div>
                      ))}
                    </div>
                    {notice && (
                      <div className="noted" role="status">
                        {notice}
                      </div>
                    )}
                    {progress ? (
                      <ProgressView
                        info={progress}
                        busy={!!busy}
                        claim={(key) => run('quests', undefined, undefined, undefined, key)}
                        reload={() => run('profile')}
                      />
                    ) : viewing ? (
                      <button className="line" onClick={() => run('profile')}>
                        Завершить просмотр и открыть достижения и награды <ArrowUpRight />
                      </button>
                    ) : null}
                  </>
                ) : (
                  <>
                    <h2>Obsidian Blue</h2>
                    <button className="line" onClick={() => showIntro(true)} disabled={!!busy}>
                      <Radio />
                      Мир ПСИ<b>Воспроизвести интро</b>
                    </button>
                    <button className="line" onClick={toggleSound}>
                      Звук при запуске<b>{soundOn ? 'Включён' : 'Выключен'}</b>
                    </button>
                    <button
                      className="line"
                      aria-pressed={motion === 'on'}
                      onClick={() => {
                        const val = motion === 'on' ? 'off' : 'on'
                        setMotion(val)
                        save('motion', val)
                      }}
                    >
                      Анимации интерфейса<b>{motion === 'on' ? 'Включены' : 'Выключены'}</b>
                    </button>
                    {notice && (
                      <div className="noted" role="status">
                        {notice}
                      </div>
                    )}
                    {options ? (
                      <SettingsView
                        busy={!!busy}
                        options={options}
                        apply={(form) => run('settings', undefined, undefined, form)}
                      />
                    ) : viewing ? (
                      <button className="line" onClick={() => run('settings')}>
                        Завершить просмотр и открыть параметры плеера <ArrowUpRight />
                      </button>
                    ) : null}
                    <p>JokerDBDTracker 1.5 · Obsidian Blue</p>
                  </>
                ))}
            </div>
          </main>
        </div>
      </div>
    </>
  )
}
createRoot(document.getElementById('root')!).render(<App />)
