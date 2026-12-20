import { test } from 'node:test'
import assert from 'node:assert/strict'
import { orderedBy, parseClock } from '../src/model.ts'
import { canonical, defaults, fromCode, prettyKey } from '../src/keys.ts'
import { tabs, communityFor, togglePanel, geometry } from '../src/panels.ts'
import { readFileSync } from 'node:fs'
test('bindings match the engine defaults and reserve M', () => {
  const source = readFileSync(new URL('../../Services/AppSettingsService.cs', import.meta.url), 'utf8')
  const entries = Array.from(
    source.matchAll(/public string (\w+Bind) \{ get; set; \} = "([^"]+)";/g),
    (m) => [m[1], m[2]],
  )
  assert.equal(entries.length, 24)
  assert.deepEqual(defaults, Object.fromEntries(entries))
  assert.equal(new Set(Object.values(defaults)).size, 24)
  assert.ok(!Object.values(defaults).includes('M'))
})
test('key codes, number aliases and unsupported keys', () => {
  for (let i = 0; i < 10; i++) {
    assert.equal(fromCode('Numpad' + i), fromCode('Digit' + i))
    assert.equal(canonical('NumPad' + i), 'D' + i)
    assert.equal(prettyKey('D' + i), String(i))
  }
  assert.equal(fromCode('KeyH'), 'H')
  assert.equal(fromCode('F24'), 'F24')
  for (const code of ['AltLeft', 'Escape', 'F25', 'Space', 'Enter', 'ArrowLeft', 'Slash2'])
    assert.equal(fromCode(code), '')
})
test('close, reopen and replace every possible panel', () => {
  for (const a of tabs) {
    for (const b of tabs) {
      const result = togglePanel(a, b)
      assert.equal(result, a === b ? null : b)
      assert.equal(togglePanel(result, null), null)
      assert.equal(togglePanel(null, b), b)
    }
  }
  assert.equal(communityFor('Чат'), 'chat')
  assert.equal(communityFor('Эффекты'), '')
  assert.equal(communityFor(null), '')
})
test('narrow layouts preserve viewport and respect explicit choice', () => {
  assert.equal(geometry(760, 354, 'auto').overlay, true)
  assert.equal(geometry(760, 354, 'side').overlay, false)
  assert.equal(geometry(1600, 450, 'overlay').size, 428)
  assert.equal(geometry(760, 400, 'side').size, 272)
})
test('edit moment time with validated hours, minutes or seconds', () => {
  assert.equal(parseClock(' 25:02:09 '), 90129)
  assert.equal(parseClock('01:20'), 80)
  assert.equal(parseClock('0'), 0)
  for (const bad of ['', '9:60', '00:78:00', '-1', '1::3', '3.5', '2147483648'])
    assert.equal(parseClock(bad), null)
})
test('channel and history ordering keep unseen entries at end without reordering input', () => {
  const videos = [0, 5, 7, 0].map((viewed, i) => ({
    viewed,
    id: String(i),
    title: '',
    date: '',
    favorite: false,
    seconds: 0,
  }))
  assert.deepEqual(
    orderedBy(videos, 'Сначала недавние').map((v) => v.viewed),
    [7, 5, 0, 0],
  )
  assert.deepEqual(
    orderedBy(videos, 'Сначала ранние').map((v) => v.viewed),
    [5, 7, 0, 0],
  )
  assert.deepEqual(
    orderedBy(videos, 'Канал').map((v) => v.viewed),
    [0, 5, 7, 0],
  )
})
