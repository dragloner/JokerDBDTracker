import { chromium } from 'playwright-core'
import { preview } from 'vite'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { resolve } from 'node:path'
import { mkdtempSync, mkdirSync, writeFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
const profile = mkdtempSync(resolve(tmpdir(), 'jdbd15-'))
mkdirSync(resolve(profile, 'local'))
const videos = Array.from({ length: 145 }, (_, i) => ({
  VideoId: 'v' + String(i).padStart(10, '0'),
  Title: 'Dead by Daylight. Ответы на вопросы перед турниром ' + i + ' ' + 'ДлинноеНазвание'.repeat(10),
}))
writeFileSync(resolve(profile, 'local/catalog.json'), JSON.stringify(videos))
mkdirSync(resolve(profile, 'data'))
writeFileSync(
  resolve(profile, 'data/watch-history.json'),
  JSON.stringify({
    LastWatchedByVideoId: {},
    LastPlaybackSecondsByVideoId: Object.fromEntries(videos.map((v, i) => [v.VideoId, 120 + i])),
  }),
)
function invoke(req) {
  assert.ok(['snapshot', 'favorite'].includes(req.Action))
  const result = spawnSync('engine/JokerDBDTracker.exe', [], {
    input: JSON.stringify(req),
    timeout: 12000,
    env: { ...process.env, JOKERDBD_DATA_ROOT: profile },
  })
  assert.equal(result.status, 0, result.stderr.toString())
  return JSON.parse(result.stdout)
}
const server = await preview({ preview: { host: '127.0.0.1', port: 4192, strictPort: true } })
let browser
try {
  browser = await chromium.launch({ channel: 'chrome', headless: true })
  const p = await browser.newPage()
  const errors = []
  p.on('pageerror', (e) => errors.push(String(e)))
  p.setDefaultTimeout(5000)
  await p.exposeFunction('bridge', invoke)
  await p.addInitScript(() => {
    const signal = (detail) => window.dispatchEvent(new CustomEvent('tracker-surface', { detail }))
    let finish
    window.__TAURI_INTERNALS__ = {
      invoke: async (cmd, { request, control }) => {
        if (cmd === 'surface') {
          if (control.kind === 'stop') finish(await window.bridge({ Action: 'snapshot' }))
          if (control.kind === 'switch') setTimeout(() => signal('playing:' + control.id), 20)
          if (control.kind === 'area') window.lastBounds = control.bounds
          return true
        }
        if (request.Action === 'play')
          return new Promise((resolve) => {
            finish = resolve
            setTimeout(() => signal('playing:' + request.Id), 20)
          })
        return window.bridge(request)
      },
    }
  })
  await p.route('https://i.ytimg.com/**', (r) => r.abort())
  await p.goto('http://127.0.0.1:4192')
  await p.locator('.psiEnter').click()
  await p.waitForSelector('.psi', { state: 'detached' })
  await p.waitForSelector('.hero').catch(async (e) => {
    console.error(await p.locator('body').innerText(), errors)
    throw e
  })
  await p.evaluate(() => (document.body.dataset.motion = 'off'))
  for (const [width, height] of [
    [760, 520],
    [911, 512],
    [1091, 620],
    [1220, 640],
    [1366, 768],
    [1536, 864],
    [1920, 1080],
    [2560, 1440],
  ]) {
    await p.setViewportSize({ width, height })
    await p.waitForFunction(
      () => document.querySelector('.rail').scrollWidth > document.querySelector('.rail').clientWidth,
    )
    const clips = await p.evaluate(() =>
      [...document.querySelectorAll('nav button,.hero button,header button,main,aside,.workspace,.page')]
        .filter((el) => el.scrollWidth > el.clientWidth + 1)
        .map((el) => el.outerHTML.slice(0, 100)),
    )
    assert.deepEqual(clips, [], width + ' ' + clips)
    console.log('PASS', width, height)
    if (width === 1366) await p.screenshot({ path: '../artifacts/preview15.png' })
  }
  const rail = p.locator('.rail').first()
  assert.equal(await rail.locator('article').count(), 145)
  await rail.hover()
  await p.mouse.wheel(0, 480)
  await p.waitForFunction(() => document.querySelector('.rail').scrollLeft > 0)
  await rail.evaluate((el) => (el.scrollLeft = el.scrollWidth))
  await rail.locator('article').last().click({ trial: true })
  await p.locator('.hero [title="В избранное"]').click()
  await p.waitForSelector('.hero [title="Удалить из избранного"]')
  await p.locator('.hero [title="В очередь"]').click()
  await p.locator('nav [title="Очередь"]').click()
  assert.equal(await p.locator('article').count(), 1)
  await p.reload()
  await p.waitForSelector('.psiEnter')
  await p.keyboard.press('Enter')
  await p.waitForSelector('.psi', { state: 'detached' })
  await p.waitForSelector('.hero [title="Удалить из избранного"]')
  await p.waitForSelector('.hero [title="Убрать из очереди"]')
  await p.locator('input').fill('турниром 143')
  await p.waitForSelector('.cards article')
  assert.equal(await p.locator('.cards article').count(), 1)
  await p.keyboard.press('Escape')
  for (const name of ['Библиотека', 'Избранное', 'История', 'Профиль', 'Настройки', 'Моменты', 'Главная']) {
    await p.locator('nav [title="' + name + '"]').click()
    await p.locator('h1').getByText(name).waitFor()
  }
  await p.locator('.hero .primary').click()
  await p.waitForSelector('.stage[data-ready=true]')
  for (const [width, height] of [
    [760, 520],
    [960, 580],
    [981, 640],
    [1250, 720],
    [1600, 900],
  ]) {
    await p.setViewportSize({ width, height })
    await p.waitForFunction(() => {
      const r = document.querySelector('.viewport').getBoundingClientRect()
      return window.lastBounds?.join() === [r.x, r.y, r.width, r.height].map(Math.round).join()
    })
    const bounds = await p.locator('.viewport').boundingBox()
    assert.ok(bounds.width >= 480 && bounds.height >= 210, JSON.stringify(bounds))
    assert.ok(bounds.x + bounds.width <= width + 1 && bounds.y + bounds.height <= height + 1)
    if (width === 1250) await p.screenshot({ path: '../artifacts/stage15.png' })
  }
  await p.locator('.playlist input').fill('турниром 143')
  await p.locator('.track').click()
  await p.waitForSelector('.track[aria-current=true]')
  assert.match(await p.locator('.playing strong').innerText(), /143/)
  await p.locator('nav [title="Библиотека"]').click()
  await p.waitForSelector('.floating')
  await p.locator('.cards .watch').first().click()
  await p.waitForSelector('.stage:not(.floating)[data-ready=true]')
  await p.locator('[title="Вернуться"]').click()
  await p.waitForSelector('.stage', { state: 'detached' })
  assert.equal(browser.contexts()[0].pages().length, 1)
  console.log('PASS embedded viewport, search, switching, mini mode, return')
  assert.deepEqual(errors, [])
  console.log('PASS scrolling, persisted favorites and queue, Cyrillic search, navigation')
} finally {
  await browser?.close()
  await server.close()
  rmSync(profile, { recursive: true })
}
