import { chromium } from 'playwright-core'
import { preview } from 'vite'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

const server = await preview({ preview: { host: '127.0.0.1', port: 4193, strictPort: true } })
const browser = await chromium.launch({
  executablePath: process.env.CHROMIUM || undefined,
  channel: process.env.CHROMIUM ? undefined : 'chrome',
})
try {
  const page = await browser.newPage({ viewport: { width: 1472, height: 848 } })
  const errors = []
  page.setDefaultTimeout(4000)
  page.on('pageerror', (e) => errors.push(String(e)))
  await page.route('https://i.ytimg.com/**', (r) => r.abort())
  await page.addInitScript(() => {
    localStorage.setItem('jdbd.panelWidth', '389')
    const id = '6jWDS95LTAM'
    const videos = [
      {
        id,
        title: 'Стрим по Dead By Daylight. Токсит Joker — Ман ливнул, чат поржал и угарнул',
        date: '',
        seconds: 1200,
        viewed: 20,
        favorite: true,
      },
      { id: 'v0000000001', title: 'Следующий стрим', date: '', seconds: 120, viewed: 1, favorite: false },
    ]
    const state = {
      id,
      loading: false,
      flags: Array.from({ length: 15 }, (_, i) => i === 3 || i === 5),
      sliders: Array.from({ length: 19 }, (_, i) => ({
        name: 's' + i,
        min: 0,
        max: 100,
        value: i === 0 ? 68 : 42,
      })),
      presets: [{ name: 'JFire', description: 'Бас' }],
      slots: [{ name: '', filled: false }],
      moments: [{ id: 'moment-one', label: 'Заметка', seconds: 120 }],
      community: '',
    }
    const library = {
      videos,
      queue: [],
      moments: [],
      watched: 0,
      days: 2,
      prestige: 0,
      xp: 0,
      achievements: 0,
    }
    const signal = (detail) => window.dispatchEvent(new CustomEvent('tracker-surface', { detail }))
    const sync = () =>
      window.dispatchEvent(new CustomEvent('tracker-tools', { detail: structuredClone(state) }))
    window.setPanelKey = (key) => {
      state.binds = { HideEffectsPanelBind: key }
      sync()
    }
    window.commands = []
    window.playerShown = () => {
      state.loading = false
      sync()
    }
    window.__TAURI_INTERNALS__ = {
      invoke: async (cmd, { request, control }) => {
        if (cmd === 'surface') {
          window.commands.push(control)
          if (control.kind === 'area') {
            if (window.delayArea) {
              window.delayArea = false
              await new Promise((resolve) => (window.finishArea = resolve))
            }
            window.area = control
          }
          if (control.kind === 'tool') {
            if (control.name === 'community') state.community = control.text
            if (control.name === 'preset' && control.value === 0) {
              state.flags.fill(false)
              state.sliders[10].value = 2.2
            }
            if (control.name.startsWith('Fx')) state.flags[+control.name.slice(2) - 1] = control.value === 1
            sync()
          }
          if (control.kind === 'switch')
            setTimeout(() => {
              state.id = control.id
              state.loading = true
              signal('playing:' + control.id)
              sync()
            }, 15)
          if (control.kind === 'stop') window.finish(library)
          return true
        }
        if (request.Action === 'play')
          return new Promise((resolve) => {
            window.finish = resolve
            setTimeout(() => {
              signal('playing:' + request.Id)
              sync()
            }, 20)
          })
        return library
      },
    }
  })
  await page.goto('http://127.0.0.1:4193')
  await page.locator('.psiEnter').click()
  await page.locator('.hero .primary').click()
  await page.waitForSelector('.stage[data-ready=true]')
  const panel = (name) => page.locator('.toolTabs button[aria-label="' + name + '"]')
  const fx = page.locator('[data-fx="1"]')
  const mode = (detail) =>
    page.evaluate((signal) => window.dispatchEvent(new CustomEvent('tracker-surface', { detail: signal })), detail)
  const edge = page.locator('.edgeTools')
  await page.setViewportSize({ width: 2560, height: 1440 })
  await page.evaluate(() => (window.commands.length = 0))
  await mode('fullscreen')
  await edge.waitFor()
  const entry = await page.evaluate(() => commands.filter(c => c.kind === 'area' && c.bounds[0] === 0))
  assert.ok(entry.length)
  assert.deepEqual(entry.map(c => c.bounds), [[0, 0, 2560, 1440]], 'No intermediate panel-sized frame on entry')
  assert.deepEqual(entry[0].edge, [2542, 676, 18, 88], 'Only the edge button may occlude video')
  await page.evaluate(() => (window.delayArea = true))
  await page.keyboard.press('h')
  await page.waitForFunction(() => window.finishArea !== undefined)
  await page.keyboard.press('h')
  await edge.waitFor()
  await page.evaluate(() => window.finishArea())
  await page.waitForFunction(() => window.area.bounds[2] === 2560 && window.area.bounds[3] === 1440)
  await mode('restore')
  await page.locator('.playlist').waitFor()
  await page.locator('.splitHandle').dblclick()
  await page.setViewportSize({ width: 1472, height: 848 })
  const reset = page.getByRole('button', { name: 'Сбросить эффекты и звук', exact: true })
  for (const name of ['Пресеты', 'Звук', 'Эффекты']) {
    await panel('Пресеты').click()
    await page.locator('.preset').click()
    if (name !== 'Пресеты') await panel(name).click()
    assert.equal(await reset.count(), 1, 'Combined reset missing in ' + name)
    assert.equal(await reset.isEnabled(), true, 'Audio alone must allow reset in ' + name)
    const start = await page.evaluate(() => window.commands.length)
    await reset.click()
    assert.deepEqual(
      await page.evaluate(
        (i) => window.commands.slice(i).filter((c) => c.kind === 'tool').map((c) => c.name),
        start,
      ),
      ['ResetEffectsButton'],
    )
    assert.equal(await page.locator('.paneHeader h2').innerText(), name)
    await panel(name).click()
  }
  await panel('Эффекты').click()
  await fx.waitFor()
  if (process.env.FRAME) {
    const image = readFileSync(process.env.FRAME).toString('base64')
    await page.addStyleTag({
      content:
        '.viewport{background:black url(data:image/jpeg;base64,' +
        image +
        ') center/contain no-repeat!important}',
    })
    await page.mouse.move(0, 0)
    await page.waitForTimeout(500)
    await page.screenshot({ path: '/tmp/player151.png' })
  }
  await panel('Эффекты').click()
  await page.keyboard.press('h')
  await fx.waitFor()
  await panel('Чат').click()
  await page.waitForFunction(() => window.area?.pane)
  await page.keyboard.press('h')
  await page.evaluate(() =>
    window.dispatchEvent(new CustomEvent('tracker-tools', { detail: { id: 'old', community: 'chat' } })),
  )
  const expectHidden = async () => {
    assert.equal(await page.locator('.sidePane').count(), 0, 'H must hide the open panel')
    await page.waitForFunction(() => !window.area.pane)
  }
  const nativeToggle = () =>
    page.evaluate(() => window.dispatchEvent(new CustomEvent('tracker-surface', { detail: 'effects' })))
  await expectHidden()
  await nativeToggle()
  await page.locator('.paneHeader h2').getByText('Чат').waitFor()
  await page.waitForFunction(() => window.area.pane)
  await nativeToggle()
  await page.waitForSelector('.sidePane', { state: 'detached' })
  for (const name of ['Стримы', 'Эффекты', 'Звук', 'Пресеты', 'Моменты', 'Комментарии']) {
    await panel(name).click()
    await page.keyboard.press('h')
    await expectHidden()
    await page.keyboard.press('h')
    assert.equal(await page.locator('.paneHeader h2').innerText(), name)
    await page.keyboard.press('Escape')
  }
  await panel('Эффекты').click()
  await page.keyboard.press('h')
  await page.waitForSelector('.sidePane', { state: 'detached' })
  await page.evaluate(() =>
    window.dispatchEvent(new CustomEvent('tracker-surface', { detail: 'fullscreen' })),
  )
  await page.locator('.edgeTools').click()
  await panel('Пресеты').click()
  await nativeToggle()
  await page.locator('.edgeTools').waitFor()
  await page.keyboard.press('h')
  await page.locator('.paneHeader h2').getByText('Пресеты').waitFor()
  await page.evaluate(() => window.setPanelKey('F6'))
  await page.keyboard.press('h')
  assert.equal(await page.locator('.paneHeader h2').innerText(), 'Пресеты')
  await page.keyboard.press('F6')
  await expectHidden()
  await page.locator('.edgeTools').click()
  assert.equal(await page.locator('.paneHeader h2').innerText(), 'Пресеты')
  await page.evaluate(() => window.setPanelKey('H'))
  await panel('Эффекты').click()
  for (const [width, height] of [
    [760, 520],
    [911, 512],
    [1024, 580],
    [1366, 768],
    [1600, 900],
    [1920, 1080],
    [2560, 1440],
  ]) {
    await page.setViewportSize({ width, height })
    await page.waitForTimeout(120)
    const clips = await page.evaluate(() =>
      [...document.querySelectorAll('.sidePane,.toolTabs,.stage,.paneHeader,.effect button,.effectStatus button,.toolTabs button')]
        .filter((el) => el.clientWidth + 1 < el.scrollWidth)
        .map((el) => el.className),
    )
    assert.deepEqual(clips, [], width + ' ' + clips)
    assert.ok((await page.locator('.viewport').boundingBox()).width >= 470)
  }
  await page.evaluate(() => window.dispatchEvent(new CustomEvent('tracker-surface', { detail: 'restore' })))
  await panel('Стримы').click()
  await page.locator('.playlist input').fill('h')
  await page.locator('.playlist input').press('h')
  assert.equal(await page.locator('.playlist input').inputValue(), 'hh')
  await page.locator('.playlist input').blur()
  await page.evaluate(() =>
    window.dispatchEvent(new CustomEvent('tracker-surface', { detail: 'capture:630' })),
  )
  await page.waitForFunction(() => document.activeElement?.placeholder === 'Название момента')
  assert.equal(await page.locator('[aria-label="Время"]').inputValue(), '00:10:30')
  await page.keyboard.type('h test')
  await page.keyboard.press('Enter')
  await page.waitForFunction(() =>
    commands.some((c) => c.name === 'captured' && c.value === 630 && c.text === 'h test'),
  )
  await page.locator('[title="Изменить момент"]').click()
  await page.locator('[aria-label="Время"]').fill('00:02:69')
  assert.equal(await page.locator('.slot button').first().isDisabled(), true)
  await page.locator('[aria-label="Время"]').fill('00:02:31')
  await page.locator('.slot button').first().click()
  await page.waitForFunction(() => commands.some((c) => c.name === 'editMoment' && c.value === 151))
  await panel('Эффекты').click()
  for (let n = 0; n < 10; n++) {
    await panel('Чат').click()
    await page.waitForFunction(() => window.area?.pane)
    await panel('Комментарии').click()
    await panel('Эффекты').click()
    await fx.waitFor()
  }
  await page.locator('[title="Поверх видео"]').click()
  await page.waitForFunction(() => area.crop > 0)
  await page.locator('.splitHandle').press('ArrowLeft')
  await page.waitForFunction(() => area.crop > 354)
  await page.locator('[title="Закрепить сбоку"]').click()
  await page.waitForFunction(() => area.crop === 0)
  await page.locator('.stagebar [title="Следующий стрим"]').click()
  await page.waitForSelector('.stage[data-ready=true]')
  await page.locator('.viewport [role="status"]').waitFor()
  await page.evaluate(() => window.playerShown())
  await page.locator('.viewport [role="status"]').waitFor({ state: 'detached' })
  await page.locator('[title="Мини-плеер"]').click()
  await page.locator('.floating').waitFor()
  await page.locator('[title="Развернуть"]').click()
  await fx.waitFor()
  assert.equal(browser.contexts()[0].pages().length, 1)
  await page.locator('[title="Вернуться"]').click()
  await page.waitForSelector('.stage', { state: 'detached' })
  assert.deepEqual(errors, [])
  console.log('PASS H and remapping, native toggle, combined reset, stale chat, fullscreen, 7 sizes, typing')
} finally {
  await browser.close()
  await server.close()
}
