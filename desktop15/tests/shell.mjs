import { chromium } from 'playwright-core'
import { preview } from 'vite'
import assert from 'node:assert/strict'
import { defaults } from '../src/keys.ts'
const server = await preview({ preview: { host: '127.0.0.1', port: 4194, strictPort: true } })
const browser = await chromium.launch({
  executablePath: process.env.CHROMIUM || undefined,
  channel: process.env.CHROMIUM ? undefined : 'chrome',
})
try {
  const page = await browser.newPage({ viewport: { width: 1440, height: 840 } })
  const errors = []
  page.setDefaultTimeout(5000)
  page.on('pageerror', (e) => errors.push(String(e)))
  await page.route('https://i.ytimg.com/**', (r) =>
    process.env.FRAME ? r.fulfill({ path: process.env.FRAME }) : r.abort(),
  )
  await page.addInitScript((defaults) => {
    const videos = Array.from({ length: 28 }, (_, i) => ({
      id: String(i).padStart(11, '0'),
      title:
        i === 0
          ? 'Стрим по Dead By Daylight. Токсит Joker — Ман ливнул, чат поржал и угарнул'
          : 'Dead By Daylight. ' + i + ' ' + 'ДлинноеНазвание'.repeat(12),
      viewed: 1000 - i,
      seconds: 1200 + i,
      favorite: i % 2 === 0,
      date: '',
    }))
    const lib = {
      videos,
      xp: 10234,
      achievements: 15,
      days: 12,
      watched: 24982,
      prestige: 1,
      queue: [],
      language: 'ru',
      moments: videos.map((v, i) => ({ id: v.id, title: v.title, label: 'Момент ' + i, seconds: v.seconds })),
    }
    let options = {
      ...defaults,
      Language: 'ru',
      UiScale: '1',
      FullscreenBehavior: 'auto',
      SoundSpamMode: 'False',
      LoggingEnabled: 'True',
      AnimationsEnabled: 'True',
    }
    const progress = {
      level: 4,
      streak: 3,
      remaining: 25,
      badges: videos.map((v) => ({ Title: v.title, Description: 'Описание', IsUnlocked: v.favorite })),
      daily: [],
      weekly: [],
    }
    window.__TAURI_INTERNALS__ = {
      invoke: async (cmd, { request }) => {
        if (request.Action === 'settings') {
          options = { ...options, ...request.Options }
          lib.language = options.Language
          lib.uiScale = +options.UiScale
          return { ...lib, details: { options } }
        }
        if (request.Action === 'profile') return { ...lib, details: progress }
        return { ...lib }
      },
    }
  }, defaults)
  await page.goto('http://127.0.0.1:4194')
  await page.locator('.psiEnter').click()
  await page.waitForSelector('.psi', { state: 'detached' })
  await page.evaluate(() => (document.body.dataset.motion = 'off'))
  const nav = (title) => page.locator('nav [title="' + title + '"]').click()
  const check = async (name) => {
    await page.waitForTimeout(70)
    const clips = await page.evaluate(() =>
      [
        ...document.querySelectorAll(
          '.shell,.workspace,main,.page,nav button,header,.pref,.detailbar,.medal,.hero button,.row.tools,.stick button,.line,.captureRow button,.stats>div',
        ),
      ]
        .filter(
          (el) => el.clientWidth + 2 < el.scrollWidth || el.getBoundingClientRect().right > innerWidth + 3,
        )
        .map((el) => [el.className, el.clientWidth, el.scrollWidth, el.getBoundingClientRect().right]),
    )
    assert.deepEqual(clips, [], name + ' ' + JSON.stringify(clips.slice(0, 4)))
  }
  const rail = page.locator('.rail').first()
  await rail.hover()
  await page.mouse.wheel(0, 380)
  await page.waitForFunction(() => document.querySelector('.rail').scrollLeft > 0)
  for (const name of [
    'Главная',
    'Библиотека',
    'Избранное',
    'История',
    'Очередь',
    'Моменты',
    'Профиль',
    'Настройки',
  ]) {
    await nav(name)
    if (name === 'Профиль') await page.locator('.medal').first().waitFor()
    if (name === 'Настройки') await page.locator('.captureRow').first().waitFor()
    for (const [width, height] of [
      [760, 520],
      [911, 580],
      [1100, 650],
      [1366, 768],
      [1600, 900],
      [1920, 1080],
      [2560, 1440],
    ]) {
      await page.setViewportSize({ width, height })
      await check(name + ' ' + width)
      if (process.env.FRAME && width === 1366 && ['Главная', 'Настройки', 'Профиль'].includes(name))
        await page.screenshot({ path: '/tmp/' + name + '.png' })
    }
  }
  await page.setViewportSize({ width: 1366, height: 768 })
  const bind = page.locator('[data-capture]').first()
  assert.equal(await page.locator('[data-capture]').count(), 24)
  await bind.click()
  await page.keyboard.press('m')
  assert.equal(await bind.getAttribute('aria-pressed'), 'true')
  await page.keyboard.press('Escape')
  assert.equal(await bind.innerText(), 'H')
  await bind.click()
  await page.keyboard.press('c')
  assert.equal(await page.locator('.stick .primary').isDisabled(), true)
  await bind.click()
  await page.keyboard.press('F6')
  assert.equal(await bind.innerText(), 'F6')
  await page.locator('.captureRow button[title]').first().click()
  assert.equal(await bind.innerText(), 'H')
  await page.locator('select[aria-label="Язык интерфейса"]').selectOption('en')
  await page.locator('input[type=range]').evaluate((input) => {
    input.focus()
  })
  await page.keyboard.press('End')
  await page.locator('.stick .primary').click()
  await page.waitForFunction(() => document.documentElement.lang === 'en')
  for (const name of ['Settings', 'Library', 'Home']) {
    await nav(name)
    for (const width of [760, 1024, 1130, 1366, 1920]) {
      await page.setViewportSize({ width, height: 768 })
      await check(name + ' zoom ' + width)
    }
  }
  assert.deepEqual(errors, [])
  console.log('PASS 8 sections x 7 window sizes, rail, capture, conflicts, reset, language, UI scale')
} finally {
  await browser.close()
  await server.close()
}
