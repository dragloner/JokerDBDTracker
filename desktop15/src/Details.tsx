import { useState, useEffect } from 'react'
import { Trophy, LockKeyhole, Target, Check, Save, RotateCcw } from 'lucide-react'
export const effects = [
  'Без цвета',
  'Сепия',
  'Инверсия',
  'Высокий контраст',
  'Затемнение',
  'Насыщенность',
  'Сдвиг оттенка',
  'Размытие',
  'Фишай',
  'VHS-сканлайн',
  'Тряска кадра',
  'Горизонтальное зеркало',
  'JPEG-помехи',
  'Холодный тон',
  'Вертикальное зеркало',
]
export const sounds = ['Aura Farm', 'Смех', 'ПСИ', 'Респект', 'Грусть', 'Да уж точно', 'Diss song']
type Quest = {
  ClaimKey: string
  Title: string
  Description: string
  ProgressText: string
  RewardText: string
  StatusText: string
  IsClaimEnabled: boolean
  IsClaimVisible: boolean
  ClaimButtonText: string
}
export type Progress = {
  badges: { Title: string; Description: string; IsUnlocked: boolean }[]
  daily: Quest[]
  weekly: Quest[]
  streak: number
  level: number
  remaining: number
  claimed: boolean
}
export type Options = Record<string, string>
export function ProgressView({
  info,
  claim,
  busy,
  reload,
}: {
  info: Progress
  claim: (key: string) => void
  busy: boolean
  reload: () => void
}) {
  const [tasks, setTasks] = useState(false)
  const [filter, setFilter] = useState('Все')
  const count = info.badges.filter((b) => b.IsUnlocked).length
  return (
    <div className="progressView">
      <div className="detailbar">
        <button aria-pressed={!tasks} onClick={() => setTasks(false)}>
          <Trophy />
          Достижения · {count}/{info.badges.length}
        </button>
        <button aria-pressed={tasks} onClick={() => setTasks(true)}>
          <Target />
          Задания и награды
        </button>
        <span className="grow" />
        <button title="Обновить прогресс" disabled={busy} onClick={reload}>
          <RotateCcw />
        </button>
      </div>
      {tasks ? (
        <div className="detailBody">
          {(['daily', 'weekly'] as const).map((period) => (
            <div key={period}>
              <h2>{period === 'daily' ? 'Ежедневные' : 'Еженедельные'}</h2>
              <div className="medals">
                {info[period].map((q) => {
                  const parts = q.ProgressText.match(/(\d+)\s*\/\s*(\d+)/)
                  return (
                    <div key={q.ClaimKey} className={'medal task ' + (q.IsClaimEnabled ? 'earned' : '')}>
                      <strong>{q.Title}</strong>
                      <p>{q.Description}</p>
                      <em>{q.ProgressText}</em>
                      {parts && <progress value={+parts[1]} max={Math.max(1, +parts[2])} />}
                      <small>{q.StatusText}</small>
                      <div className="detailbar">
                        <b>{q.RewardText.replace(/^.*?\+/, '+')}</b>
                        {q.IsClaimVisible && (
                          <button disabled={busy || !q.IsClaimEnabled} onClick={() => claim(q.ClaimKey)}>
                            {q.ClaimButtonText}
                          </button>
                        )}
                      </div>
                    </div>
                  )
                })}
              </div>
            </div>
          ))}
        </div>
      ) : (
        <div className="detailBody">
          <div className="detailbar">
            {['Все', 'Получены', 'Закрыты'].map((name) => (
              <button key={name} onClick={() => setFilter(name)} aria-pressed={name === filter}>
                {name}
              </button>
            ))}
          </div>
          <div className="medals">
            {info.badges
              .filter((b) => filter === 'Все' || (filter === 'Получены') === b.IsUnlocked)
              .map((b) => (
                <div className={'medal ' + (b.IsUnlocked ? 'earned' : '')} key={b.Title}>
                  <div className="seal" title={b.IsUnlocked ? 'Получено' : 'Закрыто'}>
                    {b.IsUnlocked ? <Trophy /> : <LockKeyhole />}
                  </div>
                  <div>
                    <strong>{b.Title}</strong>
                    <p>{b.Description}</p>
                  </div>
                </div>
              ))}
          </div>
        </div>
      )}
    </div>
  )
}
const names: Options = {
  HideEffectsPanelBind: 'Панель эффектов',
  ToggleChatBind: 'Чат',
  ToggleCommentsBind: 'Комментарии',
  AuraFarmSoundBind: sounds[0],
  LaughSoundBind: sounds[1],
  PsiSoundBind: sounds[2],
  RespectSoundBind: sounds[3],
  SadSoundBind: sounds[4],
  DaUzhTochnoSoundBind: sounds[5],
}
effects.forEach((v, i) => (names['Effect' + (i + 1) + 'Bind'] = v))
const keys = [
  ...'ABCDEFGHIJKLNOPQRSTUVWXYZ',
  ...Array.from({ length: 10 }, (_, i) => 'D' + i),
  ...Array.from({ length: 12 }, (_, i) => 'F' + (i + 1)),
]
export function SettingsView({
  options,
  busy,
  apply,
}: {
  options: Options
  busy: boolean
  apply: (data: Options) => void
}) {
  const [form, set] = useState(options)
  useEffect(() => set(options), [options])
  const update = (k: string, v: string) => set({ ...form, [k]: v })
  const binds = Object.keys(names)
  const conflict = binds.find((k) => binds.some((other) => other !== k && form[other] === form[k]))
  const dirty = Object.keys(form).some((k) => form[k] !== options[k])
  const select = (name: string, label: string, choices: Options) => (
    <label key={name} className="pref">
      {label}
      <select aria-label={label} value={form[name]} onChange={(e) => update(name, e.target.value)}>
        {Object.entries(choices).map(([key, v]) => (
          <option key={key} value={key}>
            {v}
          </option>
        ))}
      </select>
    </label>
  )
  return (
    <div className="preferences">
      <div className="detailbar stick">
        <h2>Параметры плеера</h2>
        <span className="grow" />
        {dirty && (
          <button disabled={busy} onClick={() => set(options)}>
            Отменить
          </button>
        )}
        <button className="primary" disabled={!dirty || busy || !!conflict} onClick={() => apply(form)}>
          <Save />
          Сохранить
        </button>
        {conflict && <small>Выбери другую клавишу для «{names[conflict]}». Эта уже занята.</small>}
      </div>
      <div className="prefgrid">
        {select('Language', 'Язык плеера и заданий', { ru: 'Русский', en: 'English' })}
        {select('FullscreenBehavior', 'Полный экран', { auto: 'На весь экран', windowed: 'В окне' })}
        <label className="pref">
          Масштаб плеера
          <input
            type="range"
            min="85"
            max="135"
            step="5"
            value={Math.round(+form.UiScale * 100)}
            onChange={(e) => update('UiScale', String(+e.target.value / 100))}
          />
          {Math.round(+form.UiScale * 100)}%
        </label>
        {Object.entries({
          SoundSpamMode: 'Наложение звуков',
          ApplyEqToSoundEffects: 'Эквалайзер для звуков',
          LoggingEnabled: 'Журнал ошибок',
          AnimationsEnabled: 'Анимации плеера',
        }).map(([k, v]) => (
          <button
            className="pref"
            key={k}
            aria-pressed={form[k] === 'True'}
            onClick={() => update(k, form[k] === 'True' ? 'False' : 'True')}
          >
            {v}
            <span className="switch">{form[k] === 'True' && <Check />}</span>
          </button>
        ))}
      </div>
      <h2>Горячие клавиши</h2>
      <div className="prefgrid">
        {binds.map((k) =>
          select(
            k,
            names[k],
            Object.fromEntries([...new Set([...keys, form[k]])].map((v) => [v, v.replace(/^D(\d)$/, '$1')])),
          ),
        )}
      </div>
    </div>
  )
}
