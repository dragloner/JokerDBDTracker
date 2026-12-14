import { useState } from 'react'
import { Check, Trash2, Play, Bookmark, RotateCcw } from 'lucide-react'
import { effects, sounds } from './Details'
import { clock } from './model'
type Slider = { name: string; min: number; max: number; value: number }
export type Tools = {
  id: string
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
}: {
  tab: string
  data: Tools
  send: (name: string, value?: number, text?: string) => void
}) {
  const [slot, choose] = useState(0)
  const [title, rename] = useState(data.slots[0]?.name || '')
  const [label, edit] = useState('')
  const [confirm, ask] = useState('')
  function range(s: Slider, name: string) {
    return (
      <label key={s.name} className="adjust">
        <span>{name}</span>
        <b>{+s.value.toFixed(2)}</b>
        <input
          aria-label={name}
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
  function reset(name: string) {
    return (
      <button className="toolReset" onClick={() => send(name)}>
        <RotateCcw />
        Сбросить
      </button>
    )
  }
  return (
    <div className="toolBody">
      {tab === 'Эффекты' ? (
        <>
          {reset('ResetEffectsButton')}
          {effects.map((name, i) => {
            const slider = data.sliders[[-1, -1, -1, 0, 1, 2, 3, 4, 5, 6, 7, -1, 8, 9, -1][i]]
            return (
              <div className="effect" key={name}>
                <button
                  data-fx={i + 1}
                  aria-pressed={data.flags[i]}
                  onClick={() => send('Fx' + (i + 1), data.flags[i] ? 0 : 1)}
                >
                  {name}
                  <span className="switch">{data.flags[i] && <Check />}</span>
                </button>
                {slider && data.flags[i] && range(slider, 'Сила · ' + name)}
              </div>
            )
          })}
        </>
      ) : tab === 'Звук' ? (
        <>
          <div className="soundboard">
            {sounds.map((name, i) => (
              <button key={name} onClick={() => send(soundNames[i] + 'SoundButton')}>
                {name}
              </button>
            ))}
          </div>
          {reset('ResetAudioFxButton')}
          {audio.map((name, i) => range(data.sliders[10 + i], name))}
        </>
      ) : tab === 'Пресеты' ? (
        <>
          <div className="slot">
            <select
              aria-label="Слот пресета"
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
                  {i + 1}. {s.name || 'Свободно'}
                </option>
              ))}
            </select>
            <input
              placeholder="Название пресета"
              value={title}
              onChange={(e) => rename(e.target.value)}
              maxLength={40}
            />
            <div className="detailbar">
              <button disabled={!data.slots[slot]?.filled} onClick={() => send('loadSlot', slot)}>
                Применить
              </button>
              <button
                onClick={() => {
                  if (data.slots[slot]?.filled && confirm !== 'save') return ask('save')
                  send('saveSlot', slot, title)
                  ask('')
                }}
              >
                {confirm === 'save' ? 'Перезаписать?' : 'Сохранить'}
              </button>
              <button
                title="Очистить слот"
                disabled={!data.slots[slot]?.filled}
                onClick={() => {
                  if (confirm !== 'clear') return ask('clear')
                  send('clearSlot', slot)
                  rename('')
                  ask('')
                }}
              >
                {confirm === 'clear' ? 'Удалить?' : <Trash2 />}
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
              send('bookmark', 0, label)
              edit('')
            }}
          >
            <input
              placeholder="Название момента"
              maxLength={100}
              value={label}
              onChange={(e) => edit(e.target.value)}
            />
            <button>
              <Bookmark />
              Сохранить момент
            </button>
          </form>
          {data.moments.map((m) => (
            <div key={m.id} className="detailbar momentRow">
              <button onClick={() => send('seek', m.seconds)}>
                <Play />
                {clock(m.seconds)} · {m.label}
              </button>
              <button
                title="Удалить момент"
                onClick={() => {
                  if (confirm !== m.id) return ask(m.id)
                  send('deleteMoment', 0, m.id)
                  ask('')
                }}
              >
                {confirm === m.id ? 'Удалить?' : <Trash2 />}
              </button>
            </div>
          ))}
          {!data.moments.length && <p>В этом стриме пока нет сохранённых моментов.</p>}
        </>
      )}
    </div>
  )
}
