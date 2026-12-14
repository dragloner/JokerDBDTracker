import { chromium } from 'playwright-core'
import { preview } from 'vite'
import { spawnSync } from 'node:child_process'
import { resolve, join } from 'node:path'
import { mkdtempSync, cpSync, mkdirSync, writeFileSync, rmSync, existsSync } from 'node:fs'
import { tmpdir } from 'node:os'
import assert from 'node:assert/strict'
const profile = mkdtempSync(join(tmpdir(), 'jdbd-details-'))
const engine = resolve(process.env.TRACKER_TEST_ENGINE || 'engine/JokerDBDTracker.exe')
function invoke(req, root = profile, ok = true) {
  const r = spawnSync(engine, [], {
    input: JSON.stringify(req),
    env: { ...process.env, JOKERDBD_DATA_ROOT: root },
    timeout: 20000,
  })
  if (!ok) {
    assert.equal(r.status, 1)
    return
  }
  assert.equal(r.status, 0, String(r.stderr))
  return JSON.parse(r.stdout)
}
let server, browser
try {
  const original = resolve(process.env.APPDATA, 'com.dragloner.jokerdbdtracker.preview/profile')
  for (const sub of ['data', 'local']) {
    const dir = join(profile, sub)
    mkdirSync(dir)
    for (const name of ['watch-history', 'settings', 'timecodes', 'catalog']) {
      const f = join(original, sub, name + '.json')
      if (existsSync(f)) cpSync(f, join(dir, name + '.json'))
    }
  }
  const snap = invoke({ Action: 'snapshot' })
  const info = invoke({ Action: 'profile' })
  assert.equal(info.details.badges.length, 62)
  assert.equal(info.details.daily.length, 5)
  assert.equal(info.details.weekly.length, 4)
  assert.equal(snap.xp, info.xp)
  assert.deepEqual(snap.moments, info.moments)
  const today = info.details.daily[0].ClaimKey.split(':')[1]
  const isolated = join(profile, 'rewards')
  mkdirSync(join(isolated, 'data'), { recursive: true })
  writeFileSync(
    join(isolated, 'data/watch-history.json'),
    JSON.stringify({
      LastWatchedByVideoId: {},
      LastPlaybackSecondsByVideoId: {},
      ActiveDailyQuestDate: today,
      ActiveDailyQuestIds: [30, 45, 60, 90, 120].map((i) => 'daily_watch_' + i + 'm'),
      WatchedSecondsByDay: { [today]: 3600 },
    }),
  )
  const challenge = invoke({ Action: 'quests' }, isolated)
  const q = challenge.details.daily.find((q) => q.IsClaimEnabled)
  assert.ok(q)
  const reward = invoke({ Action: 'quests', Claim: q.ClaimKey }, isolated)
  assert.ok(reward.details.claimed)
  assert.equal(reward.xp - challenge.xp, Number(q.RewardText.match(/\+(\d+)/)[1]))
  for (const Claim of [
    q.ClaimKey,
    'invalid',
    challenge.details.daily.find((q) => !q.IsClaimEnabled).ClaimKey,
  ]) {
    const again = invoke({ Action: 'quests', Claim }, isolated)
    assert.equal(again.details.claimed, false)
    assert.equal(again.xp, reward.xp)
  }
  console.log('PASS rewards, persisted XP, duplicate, incomplete, invalid')
  const opts = invoke({ Action: 'settings' }).details.options
  invoke({ Action: 'settings', Options: { ToggleChatBind: opts.HideEffectsPanelBind } }, profile, false)
  invoke({ Action: 'settings', Options: { UiScale: 'NaN' } }, profile, false)
  assert.deepEqual(invoke({ Action: 'settings' }).details.options, opts)
  server = await preview({ preview: { host: '127.0.0.1', port: 4195, strictPort: true } })
  browser = await chromium.launch({ channel: 'chrome' })
  let p = await browser.newPage({ viewport: { width: 1280, height: 720 } })
  const errors = []
  p.on('pageerror', (e) => errors.push(String(e)))
  p.setDefaultTimeout(13000)
  await p.route('https://i.ytimg.com/**', (r) => r.abort())
  await p.exposeFunction('bridge', (r) => invoke(r))
  await p.addInitScript(() => {
    window.__TAURI_INTERNALS__ = { invoke: async (cmd, { request }) => window.bridge(request) }
  })
  await p.goto('http://127.0.0.1:4195', { waitUntil: 'domcontentloaded' })
  await p.locator('.psiEnter').click()
  await p.waitForSelector('.psi', { state: 'detached' })
  async function layout(name) {
    for (const [width, height] of [
      [760, 520],
      [981, 620],
      [1366, 768],
      [2560, 1440],
    ]) {
      await p.setViewportSize({ width, height })
      await p.waitForTimeout(300)
      const clips = await p.evaluate(() =>
        [
          ...document.querySelectorAll(
            'nav button,main,aside,.workspace,.page,.medal,.pref,.detailbar,main button',
          ),
        ]
          .filter((e) => e.scrollWidth > e.clientWidth + 1)
          .map((e) => e.className),
      )
      assert.deepEqual(clips, [], name + width + ' ' + clips)
      if (width === 1366) await p.screenshot({ path: '../artifacts/' + name + '15.png' })
    }
    console.log('PASS', name)
  }
  await p.locator('nav [title=Профиль]').click()
  await p.waitForSelector('.medal')
  assert.equal(await p.locator('.medal').count(), 62)
  await layout('Badges')
  await p.getByText('Задания и награды', { exact: true }).click()
  assert.equal(await p.locator('.task').count(), 9)
  await layout('Rewards')
  await p.locator('nav [title=Настройки]').click()
  await p.waitForSelector('.pref')
  await layout('Preferences')
  await p.getByText('Наложение звуков', { exact: true }).click()
  await p.locator('.stick .primary').click()
  await p.waitForSelector('.noted')
  const after = invoke({ Action: 'settings' }).details.options
  assert.deepEqual(after, { ...opts, SoundSpamMode: opts.SoundSpamMode === 'True' ? 'False' : 'True' })
  assert.deepEqual(errors, [])
  console.log('PASS settings persisted and validated, other settings retained')
} finally {
  await browser?.close()
  await server?.close()
  rmSync(profile, { recursive: true, force: true })
}
