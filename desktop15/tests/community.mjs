import { chromium } from 'playwright-core'
import { readFileSync } from 'node:fs'
import assert from 'node:assert/strict'

// Use the actual injected page code and its selectors, including the frame guard.
const source = readFileSync(new URL('../../PlayerWindow.Community.cs', import.meta.url), 'utf8')
function script(chat) {
  const body = source.split('private static string BuildCommunityWorkspaceScript')[1]
  const config = { mode: chat ? 'chat' : 'comments' }
  for (const [, key, a, b] of body.matchAll(
    /var (\w+Selector) = kind == PlayerCommunityDockKind.Chat\s+\? "([^"]+)"\s+: "([^"]+)";/g,
  ))
    config[key] = chat ? a : b
  config.mediaKillSelector = body.match(/var mediaKillSelector = "([^"]+)";/)[1]
  return body
    .split('return $$"""')[1]
    .split('""";')[0]
    .replace(/\{\{(\w+)\}\}/g, (_, k) => config[k])
}
const browser = await chromium.launch({
  executablePath: process.env.CHROMIUM || undefined,
  channel: process.env.CHROMIUM ? undefined : 'chrome',
})
try {
  for (const chat of [true, false]) {
    const page = await browser.newPage({ viewport: { width: 275, height: 510 } })
    const errors = []
    page.on('pageerror', (e) => errors.push(String(e)))
    await page.route('**/*', (r) =>
      r.fulfill({
        contentType: 'text/html',
        body: '<body><main id="columns"><div id="primary"><ytd-comments id="comments"><div style="height:1400px">Comments</div></ytd-comments></div><div id="secondary"><div id="secondary-inner"><ytd-live-chat-frame id="chat"><iframe id="chatframe" srcdoc="<button>Chat</button>"></iframe></ytd-live-chat-frame></div></div></main></body>',
      }),
    )
    await page.addInitScript({ content: script(chat) })
    await page.goto('https://www.youtube.com/watch?v=abcdefghijk')
    const active = page.locator(chat ? '#chatframe' : '#comments')
    await active.waitFor({ state: 'visible', timeout: 3000 })
    await page.waitForTimeout(500)
    const bounds = await active.boundingBox()
    assert.ok(bounds.width >= 270 && bounds.height >= 500, JSON.stringify(bounds))
    assert.equal(await page.locator(chat ? '#comments' : '#chatframe').isVisible(), false)
    if (chat) {
      await page.frameLocator('#chatframe').getByRole('button').click({ timeout: 2000 })
      assert.equal(
        await page.frames()[1].evaluate(() => !!document.querySelector('[id^=jdbd-community]')),
        false,
      )
    } else {
      await active.evaluate((el) => {
        el.scrollTop = 500
        el.classList.add('update')
      })
      await page.waitForTimeout(300)
      assert.equal(await active.evaluate((el) => el.scrollTop), 500)
    }
    assert.deepEqual(errors, [])
    await page.close()
  }
  console.log('PASS nested chat frame, pointer input, comments scroll, hidden sibling')
} finally {
  await browser.close()
}
