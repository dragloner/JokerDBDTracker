import { useText } from './language'
import { useEffect, useRef, useState } from 'react'
import { ArrowRight, Radio, Volume2, VolumeX, Radiation } from 'lucide-react'
import ambience from '../../Assets/Intro/psi-ambience.wav'
import wake from '../../Assets/Intro/psi-wake.wav'
import enter from '../../Assets/Intro/psi-enter.wav'
import './psi.css'

const phrases = [
  'Контроллер уже рядом.',
  'Не доверяй тишине.',
  'Сигнал проходит сквозь стены.',
  'Ты на частоте Джокера.',
  'За пределами обычного эфира.',
]
type Props = { count?: number; sound: boolean; toggle: () => void; done: () => void; motion: boolean }

export default function PsiIntro({ count, sound, toggle, done, motion }: Props) {
  const [leaving, leave] = useState(false)
  const [phrase, change] = useState(0)
  const tr = useText()
  const scene = useRef<HTMLDivElement>(null)
  const started = useRef(false)
  const [audio] = useState(() => [ambience, wake, enter].map((url) => new Audio(url)))
  const play = (index: number) => {
    void audio[index].play().catch(() => {})
  }
  useEffect(() => {
    const interval = setInterval(() => change((n) => (n + 1) % phrases.length), 8000)
    return () => {
      clearInterval(interval)
      audio.forEach((a) => {
        a.pause()
        a.removeAttribute('src')
        a.load()
      })
    }
  }, [audio])
  useEffect(() => {
    if (!sound) {
      audio.forEach((a) => a.pause())
      return
    }
    const [ambient, cue, entry] = audio
    ambient.loop = true
    ambient.volume = 0.24
    cue.volume = entry.volume = 0.22
    const update = () => {
      if (started.current) return
      if (document.hidden) {
        ambient.pause()
        cue.pause()
      } else {
        play(0)
        if (!cue.ended) play(1)
      }
    }
    update()
    document.addEventListener('visibilitychange', update)
    window.addEventListener('pointerdown', update, { once: true })
    return () => {
      document.removeEventListener('visibilitychange', update)
      window.removeEventListener('pointerdown', update)
    }
  }, [sound, audio])
  function open() {
    if (started.current) return
    started.current = true
    audio[1].pause()
    if (sound) play(2)
    leave(true)
  }
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.key === 'Enter' && !(e.target instanceof HTMLButtonElement)) {
        e.preventDefault()
        open()
      }
    }
    window.addEventListener('keydown', key)
    return () => window.removeEventListener('keydown', key)
  })
  useEffect(() => {
    if (!leaving) return
    const duration = motion ? 760 : 40
    const start = performance.now()
    const fade = setInterval(() => {
      audio[0].volume = 0.24 * Math.max(0, 1 - (performance.now() - start) / duration)
    }, 24)
    const timer = setTimeout(done, duration)
    return () => {
      clearInterval(fade)
      clearTimeout(timer)
    }
  }, [leaving, motion, audio, done])
  return (
    <div
      className={'psi ' + (leaving ? 'depart' : '')}
      role="dialog"
      aria-label={tr('Мир ПСИ')}
      ref={scene}
      onPointerMove={(e) => {
        if (!motion) return
        scene.current?.style.setProperty('--x', (0.5 - e.clientX / innerWidth) * 18 + 'px')
        scene.current?.style.setProperty('--y', (0.5 - e.clientY / innerHeight) * 12 + 'px')
      }}
    >
      <div className="psiSky" />
      <div className="mist" />
      <div className="dust" aria-hidden>
        {Array.from({ length: 42 }, (_, i) => (
          <i
            key={i}
            style={{
              left: ((i * 37) % 100) + '%',
              top: ((i * 73) % 100) + '%',
              animationDelay: -(i % 13) + 's',
              animationDuration: 8 + (i % 8) + 's',
            }}
          />
        ))}
      </div>
      <div className="psiTop">
        <Radiation />
        <strong>
          JOKER<span>DBD</span>
        </strong>
        <div className="grow" />
        <button disabled={leaving} aria-pressed={sound} onClick={toggle}>
          {sound ? <Volume2 /> : <VolumeX />}
          {tr('Звук')} {tr(sound ? 'вкл' : 'выкл')}
        </button>
      </div>
      <div className="psiCopy">
        <div className="signal">
          <Radio />
          {tr('Сигнал обнаружен')}
        </div>
        <h1>
          {tr('МИР')} <span>{tr('ПСИ')}</span>
        </h1>
        <div key={phrase} className="phrase">
          {tr(phrases[phrase])}
        </div>
        <p>{tr('Джокер. По ту сторону сигнала.')}</p>
        <button className="psiEnter" disabled={leaving} onClick={open}>
          {tr('Войти в мир ПСИ')} <ArrowRight />
        </button>
        <kbd>Enter</kbd>
      </div>
      <div className="psiBottom">
        <span>{tr('ПСИ-СЕКТОР / 01')}</span>
        <div />
        {count === undefined
          ? tr('Подключение к библиотеке…')
          : count
            ? tr('В библиотеке · ') + count
            : tr('Библиотека')}
        <b>1.5.1</b>
      </div>
    </div>
  )
}
