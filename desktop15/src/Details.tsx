import { useText } from './language'
import { canonical, defaults, fromCode, prettyKey } from './keys'
import { useState, useEffect } from 'react'
import { ChevronDown, Trophy, LockKeyhole, Target, Check, Save, RotateCcw } from 'lucide-react'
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
  const tr = useText()
  const [tasks, setTasks] = useState(false)
  const [filter, setFilter] = useState('Все')
  const count = info.badges.filter((b) => b.IsUnlocked).length
  return (
    <div className="progressView">
      <div className="detailbar">
        <button aria-pressed={!tasks} onClick={() => setTasks(false)}>
          <Trophy />
          {tr('Достижения ·')} {count}/{info.badges.length}
        </button>
        <button aria-pressed={tasks} onClick={() => setTasks(true)}>
          <Target />
          {tr('Задания и награды')}
        </button>
        <span className="grow" />
        <button title={tr('Обновить прогресс')} disabled={busy} onClick={reload}>
          <RotateCcw />
        </button>
      </div>
      {tasks ? (
        <div className="detailBody">
          {(['daily', 'weekly'] as const).map((period) => (
            <div key={period}>
              <h2>{tr(period === 'daily' ? 'Ежедневные' : 'Еженедельные')}</h2>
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
                {tr(name)}
              </button>
            ))}
          </div>
          <div className="medals">
            {info.badges
              .filter((b) => filter === 'Все' || (filter === 'Получены') === b.IsUnlocked)
              .map((b) => (
                <div className={'medal ' + (b.IsUnlocked ? 'earned' : '')} key={b.Title}>
                  <div className="seal" title={tr(b.IsUnlocked ? 'Получено' : 'Закрыто')}>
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
  HideEffectsPanelBind: 'Скрыть или показать панель',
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
  const tr = useText()
  const [form, set] = useState(options)
  const [capture, listen] = useState('')
  const [feedback, report] = useState('')
  // Opening the log also returns a fresh snapshot. Keep unsaved edits if
  // the underlying preferences have not changed.
  const snapshot = JSON.stringify(options)
  useEffect(() => {
    set(options)
    listen('')
    report('')
  }, [snapshot])
  const update = (k: string, v: string) => set({ ...form, [k]: v })
  const binds = Object.keys(names)
  const conflict = binds.find((k) =>
    binds.some((other) => other !== k && canonical(form[other]) === canonical(form[k])),
  )
  const dirty = Object.keys(form).some((k) => form[k] !== options[k])
  const select = (name: string, label: string, choices: Options) => (
    <label key={name} className="pref">
      {tr(label)}
      <select aria-label={tr(label)} value={form[name]} onChange={(e) => update(name, e.target.value)}>
        {Object.entries(choices).map(([key, v]) => (
          <option key={key} value={key}>
            {tr(v)}
          </option>
        ))}
      </select>
    </label>
  )
  return (
    <div className="preferences">
      <div className="detailbar stick">
        <h2>{tr('Параметры плеера')}</h2>
        <span className="grow" />
        {dirty && (
          <button disabled={busy} onClick={() => set(options)}>
            {tr('Отменить')}
          </button>
        )}
        <button className="primary" disabled={!dirty || busy || !!conflict} onClick={() => apply(form)}>
          <Save />
          {tr('Сохранить')}
        </button>
        {conflict && (
          <small>
            {tr('Выбери другую клавишу для «')}
            {tr(names[conflict])}
            {tr('». Эта уже занята.')}
          </small>
        )}
      </div>
      <div className="prefgrid">
        {select('Language', 'Язык интерфейса', { ru: 'Русский', en: 'English' })}
        {select('FullscreenBehavior', 'Полный экран', { auto: 'На весь экран', windowed: 'В окне' })}
        <label className="pref">
          {tr('Масштаб интерфейса')}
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
          AutoStartEnabled: 'Запускать вместе с Windows',
          AutoCheckUpdates: 'Проверять обновления при запуске',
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
            {tr(v)}
            <span className="switch">{form[k] === 'True' && <Check />}</span>
          </button>
        ))}
      </div>
      <div className="detailbar">
        <h2>{tr('Горячие клавиши')}</h2>
        <button
          onClick={() => {
            set({ ...form, ...defaults })
            report('')
            listen('')
          }}
          disabled={busy}
        >
          <RotateCcw />
          {tr('По умолчанию')}
        </button>
      </div>
      <p role="status">
        {tr(feedback || 'Нажми на клавишу и введи новую. Esc отменяет назначение. M сохраняет момент.')}
      </p>
      <div className="prefgrid">
        {binds.map((k) => (
          <div className="pref captureRow" key={k}>
            <span>{tr(names[k])}</span>
            <button
              data-capture=""
              disabled={busy}
              aria-label={tr('Назначить · ') + tr(names[k])}
              aria-pressed={capture === k}
              onClick={() => {
                listen(k)
                report('')
              }}
              onBlur={() => listen('')}
              onKeyDown={(e) => {
                if (capture !== k || e.code === 'Tab') return
                e.preventDefault()
                e.stopPropagation()
                if (e.code === 'Escape') {
                  listen('')
                  report('')
                  return
                }
                const key = fromCode(e.code)
                if (
                  !key ||
                  key === 'M' ||
                  e.ctrlKey ||
                  e.altKey ||
                  e.shiftKey ||
                  e.metaKey ||
                  e.nativeEvent.isComposing
                ) {
                  report('Выбери другую одиночную клавишу. M и клавиши управления плеером зарезервированы.')
                  return
                }
                update(k, key)
                listen('')
                report('')
              }}
            >
              {capture === k ? '…' : prettyKey(form[k])}
            </button>
            <label className="bindMenu">
              <ChevronDown />
              <select
                aria-label={tr(names[k])}
                value={form[k]}
                disabled={busy}
                onChange={(e) => update(k, e.target.value)}
              >
                {[...new Set([...keys, form[k]])].map((v) => (
                  <option key={v} value={v}>
                    {prettyKey(v)}
                  </option>
                ))}
              </select>
            </label>
            <button
              title={tr('Сбросить · ') + tr(names[k])}
              disabled={busy || form[k] === defaults[k]}
              onClick={() => update(k, defaults[k])}
            >
              <RotateCcw />
            </button>
          </div>
        ))}
      </div>
    </div>
  )
}
