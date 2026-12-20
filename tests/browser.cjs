// This fixture only approves a code after matching the rendered browser challenge.
const { chromium } = require('playwright-core')
const { spawn } = require('node:child_process')
const assert = require('node:assert/strict')
const { createInterface } = require('node:readline')
const host = spawn('dotnet', [process.env.CHECKS_DLL || __dirname + '/bin/Release/net10.0-windows10.0.22621.0/Checks.dll', '--browser'],
  { windowsHide:true, stdio:['pipe','pipe','inherit'] })
const messages = createInterface({input:host.stdout})[Symbol.asyncIterator]()
async function check() {
  const browser = await chromium.launch({channel:'msedge',headless:true})
  try {
    const page = await browser.newPage({viewport:{width:1180,height:820}})
    const errors = []
    page.on('pageerror',err => errors.push(err.message))
    page.setDefaultTimeout(8000)
    await page.goto((await messages.next()).value)
    await page.click('#request')
    const code = (await messages.next()).value
    assert.match(code,/^\d{6}$/)
    await page.waitForFunction(expected => document.querySelector('#code').textContent===expected,code)
    host.stdin.write('approve\n')
    await page.waitForSelector('#desk')
    await page.click('[data-page=system]')
    await page.click('#wallpaper')
    await page.waitForFunction(() => document.querySelector('#keyboardStatus')?.textContent.includes('Choose TUF'))
    assert.match(await page.textContent('#wallStatus'),/Enable Aftertone/)
    assert.equal(await page.isEnabled('#matching'),false)
    await page.keyboard.press('Escape')
    await page.click('#bell')
    await page.waitForSelector('#alerts')
    await page.keyboard.press('Escape')
    await page.click('[data-page=mixer]')
    await page.waitForSelector('#apps > *')
    await page.click('[data-page=deck]')
    await page.click('#edit')
    await page.selectOption('[aria-label="Add profile"]','Coding')
    await page.selectOption('[aria-label="Tile action"]','macro')
    await page.fill('[aria-label="Step value"]','10')
    await page.click('button:text-is("Save layout")')
    await page.click('[data-action=macro]')
    await page.click('#cancel')
    await page.waitForSelector('#running',{state:'hidden'})
    await page.reload()
    await page.waitForSelector('#desk')
    assert.equal(await page.locator('#profiles option').count(),2)
    for (const [width,height] of [[1024,768],[820,1180],[390,844],[320,568]]) {
      await page.setViewportSize({width,height})
      for (const tab of ['deck','system','mixer']) {
        await page.click('[data-page='+tab+']')
        assert.equal(await page.evaluate(()=>document.body.scrollWidth>innerWidth),false,'overflow on '+tab+' '+width)
      }
    }
    assert.deepEqual(errors,[])
    console.log('PASS Edge pairing, inbox, mixer, profile save, cancellation, reconnect and responsive views')
  } finally { await browser.close() }
}
check().catch(err=>{console.error(err);process.exitCode=1}).finally(()=>host.stdin.end('exit\n'))
