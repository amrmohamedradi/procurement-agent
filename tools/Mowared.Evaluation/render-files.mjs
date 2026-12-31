// Draws some of the labelled messages as pictures and PDFs, so reading files can be measured with known answers.
// Usage, from the web folder: node ../tools/Mowared.Evaluation/render-files.mjs   (needs Chrome)
// Run it only to change the files: a new picture needs a new evaluation run.
import { mkdirSync, readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const { chromium } = createRequire(join(process.cwd(), 'package.json'))('@playwright/test')
const folder = dirname(fileURLToPath(import.meta.url))
const messages = JSON.parse(readFileSync(join(folder, 'quotes.json'), 'utf8'))
const text = (id) => messages.find((m) => m.id === id).message.replace(/&/g, '&amp;').replace(/</g, '&lt;')

const chat = (body) => `<body style="margin:0;width:420px;background:#e6ddd4;font:17px 'Segoe UI';padding:28px 14px;box-sizing:border-box">
  <div dir="auto" style="background:#fff;border-radius:10px;padding:9px 12px;max-width:330px;white-space:pre-wrap;box-shadow:0 1px 1px #0003">${body}<div style="font-size:11px;color:#777;text-align:right">11:04</div></div></body>`
const paper = (body) => `<body style="margin:0;width:640px;background:#fff;font:20px/1.9 'Times New Roman';padding:48px;box-sizing:border-box">
  <div style="text-align:center;border-bottom:2px solid #333;font-weight:bold">عرض سعر / QUOTATION</div><p dir="auto" style="white-space:pre-wrap">${body}</p><p style="border-top:1px solid #999;font-size:13px;color:#666">Sales department</p></body>`
/** A page photographed with a phone: turned, soft, grey and badly lit. */
const photo = (body) => `<body style="margin:0;width:760px;height:620px;background:#6b5a48;overflow:hidden"><div style="transform:rotate(-4deg) skewX(2deg) scale(.92);filter:blur(.7px) contrast(.75) brightness(.9)">
  <div style="background:linear-gradient(110deg,#f4f1e8,#b9b4a6);width:640px;padding:44px;box-sizing:border-box;font:22px/1.9 'Tahoma'"><b>عرض سعر</b><p dir="auto" style="white-space:pre-wrap">${body}</p></div></div></body>`

const files = [
  ['n01', chat], ['n06', chat], ['n18', chat], ['n22', chat], ['n03', paper], ['n21', paper], ['n12', paper],
  ['n30', photo], ['n33', photo], ['n27', photo], ['n14', photo], ['n08', paper, 'pdf'], ['n28', paper, 'pdf'],
  ['a01', chat], ['a04', photo], ['a08', paper, 'pdf'],
]
mkdirSync(join(folder, 'files'), { recursive: true })
const browser = await chromium.launch({ channel: 'chrome' })
for (const [id, style, pdf] of files) {
  const page = await browser.newPage({ viewport: { width: 760, height: 620 } })
  await page.setContent(`<!doctype html><meta charset="utf-8">${style(text(id))}`)
  const path = join(folder, 'files', `${id}-${style.name}.${pdf ?? 'jpg'}`)
  if (pdf) await page.pdf({ path, width: '640px', height: '620px', printBackground: true })
  else await page.locator('body').screenshot({ path, type: 'jpeg', quality: style === photo ? 45 : 70 })
  await page.close()
}
await browser.close()
