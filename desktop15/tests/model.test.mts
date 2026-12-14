import test from 'node:test'
import assert from 'node:assert/strict'
import { clock, resume, ordered, matching, loadQueue } from '../src/model.ts'
const videos = [61, 60, 180, 0].map((seconds, i) => ({
  id: String(i).padStart(11, '0'),
  viewed: i,
  title: 'Длинный стрим',
  date: '',
  favorite: false,
  seconds,
}))
test('resume threshold, recency and original order', () => {
  assert.deepEqual(resume(videos), [videos[2], videos[0]])
  assert.equal(videos[0].seconds, 61)
})
test('queue ignores stale, malformed and duplicate ids', () => {
  const q = loadQueue(JSON.stringify([videos[2].id, videos[0].id, '12345678901', videos[2].id, '<script>']))
  assert.deepEqual(ordered(q, videos), [videos[2], videos[0]])
  assert.deepEqual(loadQueue('{'), [])
})
test('Russian search and long streams', () => {
  assert.equal(matching('Стрим', ' СТр '), true)
  assert.equal(clock(90005), '25:00:05')
})
