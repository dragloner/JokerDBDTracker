import { useText } from './language'
import { useState, useRef, useEffect } from 'react'
import { defaults, prettyKey } from './keys'
import {
  Blend,
  SunMoon,
  Contrast,
  Moon,
  Palette,
  Rainbow,
  Droplets,
  ScanEye,
  ScanLine,
  Vibrate,
  FlipHorizontal,
  CloudLightning,
  Snowflake,
  FlipVertical,
  Aperture,
} from 'lucide-react'
import { Pencil, Check, Trash2, Play, Bookmark, RotateCcw } from 'lucide-react'
import { effects, sounds } from './Details'
import { clock, matching, parseClock } from './model'
type Slider = { name: string; min: number; max: number; value: number }
export type Tools = {
  id: string
  loading: boolean
  binds?: Record<string, string>
  spam?: boolean
  interaction?: boolean
  flags: boolean[]
  sliders: Slider[]
  presets: { name: string; description: string }[]
  slots: { name: string; filled: boolean }[]
  status: string
  community: string
  queued: boolean
  moments: { id: string; seconds: number; label: string }[]
}
const audio = [
  'Усиление',
  'Низкие · дБ',
  'Средние · дБ',
  'Высокие · дБ',
  'Тон · полутоны',
  'Реверберация',
  'Эхо',
  'Искажение',
  'Вибрато',
]
const soundNames = ['AuraFarm', 'Laugh', 'Psi', 'Respect', 'Sad', 'DaUzhTochno', 'Diss']
export function PlayerTools({
  tab,
  data,
  send,
  capture,
  clear,
}: {
  capture?: { seconds: number; seq: number }
  clear: () => void
  tab: string
  data: Tools
  send: (name: string, value?: number, text?: string) => void
}) {
  const tr = useText()
  const [slot, choose] = useState(0)
  const [title, rename] = useState(data.slots[0]?.name || '')
  const [label, edit] = useState('')
  const [search, find] = useState('')
  const [editing, setEditing] = useState('')
  const [timestamp, time] = useState('')
  const momentInput = useRef<HTMLInputElement>(null)
  useEffect(() => {
    if (!capture) return
    setEditing('')
    time(clock(capture.seconds))
    momentInput.current?.focus()
  }, [capture])
  const [confirm, ask] = useState('')
  const glyphs = [
    Blend,
    Aperture,
    SunMoon,
    Contrast,
    Moon,
    Palette,
    Rainbow,
    Droplets,
    ScanEye,
    ScanLine,
    Vibrate,
    FlipHorizontal,
    CloudLightning,
    Snowflake,
    FlipVertical,
  ]
  function range(s: Slider, name: string) {
    if (!s) return null
    return (
      <label key={s.name} className="adjust">
        <span>{tr(name)}</span>
        <b>{+s.value.toFixed(2)}</b>
        <input
          aria-label={tr(name)}
          style={
            {
              '--level': (100 * (s.value - s.min)) / Math.max(0.001, s.max - s.min) + '%',
            } as React.CSSProperties
          }
          type="range"
          min={s.min}
          max={s.max}
          step={s.max - s.min > 10 ? 1 : 0.01}
          value={s.value}
          onChange={(e) => send(s.name, +e.target.value)}
        />
      </label>
    )
  }
  return (
    <div className="toolBody">
      {tab === 'Эффекты' ? (
        <>
          {effects.map((name, i) => {
            const Symbol = glyphs[i]
            const key = 'Effect' + (i + 1) + 'Bind'
            const slider = data.sliders[[-1, -1, -1, 0, 1, 2, 3, 4, 5, 6, 7, -1, 8, 9, -1][i]]
            return (
              <div className="effect" key={name}>
                <button
                  data-fx={i + 1}
                  aria-pressed={data.flags[i]}
                  onClick={() => send('Fx' + (i + 1), data.flags[i] ? 0 : 1)}
                >
                  <Symbol />
                  <span className="fxName">{tr(name)}</span>
                  <kbd>{prettyKey(data.binds?.[key] ?? defaults[key])}</kbd>
                  <span className="switch">{data.flags[i] && <Check />}</span>
                </button>
                {slider && data.flags[i] && range(slider, 'Сила')}
              </div>
            )
          })}
        </>
      ) : tab === 'Звук' ? (
        <>
          <button
            className="toolReset"
            aria-pressed={!!data.spam}
            onClick={() => send('spam', data.spam ? 0 : 1)}
          >
            {tr('Наложение звуков')}
            <span className="switch">{data.spam && <Check />}</span>
          </button>
          <div className="soundboard">
            {sounds.map((name, i) => (
              <button key={name} onClick={() => send(soundNames[i] + 'SoundButton')}>
                {tr(name)}
              </button>
            ))}
          </div>
          <button className="toolReset" onClick={() => send('ResetAudioFxButton')}>
            <RotateCcw />
            {tr('Сбросить только звук')}
          </button>
          {audio.map((name, i) => range(data.sliders[10 + i], name))}
        </>
      ) : tab === 'Пресеты' ? (
        <>
          <div className="slot">
            <select
              aria-label={tr('Слот пресета')}
              value={slot}
              onChange={(e) => {
                const i = +e.target.value
                choose(i)
                rename(data.slots[i].name || '')
                ask('')
              }}
            >
              {data.slots.map((s, i) => (
                <option key={i} value={i}>
                  {i + 1}. {s.name || tr('Свободно')}
                </option>
              ))}
            </select>
            <input
              placeholder={tr('Название пресета')}
              value={title}
              onChange={(e) => rename(e.target.value)}
              maxLength={40}
            />
            <div className="detailbar">
              <button disabled={!data.slots[slot]?.filled} onClick={() => send('loadSlot', slot)}>
                {tr('Применить')}
              </button>
              <button
                onClick={() => {
                  if (data.slots[slot]?.filled && confirm !== 'save') return ask('save')
                  send('saveSlot', slot, title)
                  ask('')
                }}
              >
                {tr(confirm === 'save' ? 'Перезаписать?' : 'Сохранить')}
              </button>
              <button
                title={tr('Очистить слот')}
                disabled={!data.slots[slot]?.filled}
                onClick={() => {
                  if (confirm !== 'clear') return ask('clear')
                  send('clearSlot', slot)
                  rename('')
                  ask('')
                }}
              >
                {confirm === 'clear' ? tr('Удалить?') : <Trash2 />}
              </button>
            </div>
            <small role="status">{data.status}</small>
          </div>
          {data.presets.map((p, i) => (
            <button className="preset" key={p.name} onClick={() => send('preset', i)}>
              <strong>{p.name}</strong>
              <em>{p.description}</em>
            </button>
          ))}
        </>
      ) : (
        <>
          <form
            className="slot"
            onSubmit={(e) => {
              e.preventDefault()
              if (editing) {
                const seconds = parseClock(timestamp)
                if (seconds === null || !label.trim()) return
                send('editMoment', seconds, JSON.stringify({ id: editing, label }))
                setEditing('')
              } else if (capture) {
                const seconds = parseClock(timestamp)
                if (seconds === null) return
                send('captured', seconds, label)
                clear()
              } else send('bookmark', 0, label)
              edit('')
            }}
          >
            <input
              placeholder={tr('Название момента')}
              ref={momentInput}
              maxLength={100}
              value={label}
              onChange={(e) => edit(e.target.value)}
            />
            {(editing || capture) && (
              <input
                aria-label={tr('Время')}
                placeholder="00:00:00"
                value={timestamp}
                onChange={(e) => time(e.target.value)}
              />
            )}
            <button
              disabled={
                (!!editing && !label.trim()) || (!!(editing || capture) && parseClock(timestamp) === null)
              }
            >
              <Bookmark />
              {tr(editing ? 'Сохранить изменения' : 'Сохранить момент')}
            </button>
            {(editing || capture) && (
              <button
                type="button"
                onClick={() => {
                  clear()
                  setEditing('')
                  edit('')
                }}
              >
                {tr('Отмена')}
              </button>
            )}
          </form>
          <label className="search">
            <input
              placeholder={tr('Название или время')}
              value={search}
              onChange={(e) => find(e.target.value)}
            />
          </label>
          {data.moments
            .filter((m) => matching(m.label + ' ' + clock(m.seconds), search))
            .map((m) => (
              <div key={m.id} className="detailbar momentRow">
                <button onClick={() => send('seek', m.seconds)}>
                  <Play />
                  {clock(m.seconds)} · {m.label}
                </button>
                <button
                  title={tr('Изменить момент')}
                  onClick={() => {
                    clear()
                    setEditing(m.id)
                    edit(m.label)
                    time(clock(m.seconds))
                    ask('')
                    momentInput.current?.focus()
                  }}
                >
                  <Pencil />
                </button>
                <button
                  title={tr('Удалить момент')}
                  onClick={() => {
                    if (confirm !== m.id) return ask(m.id)
                    if (editing === m.id) {
                      setEditing('')
                      edit('')
                    }
                    send('deleteMoment', 0, m.id)
                    ask('')
                  }}
                >
                  {confirm === m.id ? tr('Удалить?') : <Trash2 />}
                </button>
              </div>
            ))}
          {!data.moments.length && <p>{tr('В этом стриме пока нет сохранённых моментов.')}</p>}
        </>
      )}
    </div>
  )
}
