// Stands in for Google in the browser tests: same address and shape, fixed answers, no key and no network.
import { createServer } from 'node:http'

const nothing = { value: null, quote: null }
const never = { day: null, month: null, year: null, inDays: null, inHours: null, weekday: null, quote: null }

const send = (response, parts) => {
  response.setHeader('Content-Type', 'application/json')
  response.end(JSON.stringify({ candidates: [{ content: { role: 'model', parts }, finishReason: 'STOP' }], usageMetadata: { promptTokenCount: 1, candidatesTokenCount: 1 } }))
}

/** Chooses tools the way the instructions ask. */
function nextTool(contents) {
  const use = (name, args = {}) => ({ functionCall: { name, args } })
  const task = JSON.parse(contents[0].parts[0].text)
  const last = contents.length > 1 ? contents.at(-1).parts.at(-1).functionResponse : null
  if (!last && task.can_ask_suppliers) return [use('send_rfq')]
  const waiting = task.suppliers.filter((s) => s.state === 'Waiting')
  if (!last && waiting.length) return waiting.map((s) => use('parse_quote', { message_id: s.message_id }))
  if (!last || last.name === 'parse_quote') return [use('compare')]
  if (last.name === 'compare' && last.response.can_draft) return [use('draft_po', { quote_id: last.response.recommended_quote_id })]
  return [{ text: 'done' }]
}

createServer((request, response) => {
  if (request.method !== 'POST') return response.end('ok')
  let body = ''
  request.on('data', (part) => { body += part })
  request.on('end', () => {
    const question = JSON.parse(body)
    if (question.tools) return send(response, nextTool(question.contents))
    const [part] = question.contents[0].parts
    // "Sees" the same quote in every picture, and nothing in a PDF.
    if (part.inlineData) return send(response, [{ text: part.inlineData.mimeType === 'application/pdf' ? 'NO TEXT' : 'الطن ب 970 جنيه شامل الضريبة، عندي 10 طن، التسليم خلال 3 ايام والعرض ساري 48 ساعة، الدفع كاش' }])
    const message = part.text
    if (message.includes('BROKEN')) { response.statusCode = 400; return response.end('{}') }
    const price = /ب (\d+) جنيه/.exec(message)[1]
    const says = (words, value) => (message.includes(words) ? { ...value, quote: words } : null)
    const answer = {
      unitPrice: { value: Number(price), quote: `الطن ب ${price} جنيه` }, currency: { value: 'EGP', quote: 'جنيه' }, priceUnit: { value: 'Tonne', quote: 'الطن' },
      priceIncludesVat: says('شامل الضريبة', { value: true }) ?? nothing, quantity: { value: 10, quote: '10 طن' }, quantityUnit: { value: 'Tonne', quote: '10 طن' },
      // Not in the message. The server must refuse it.
      deliveryCost: { value: 0, perUnit: false, quote: 'النقل مجاني' },
      deliveryDate: { ...never, inDays: 3, quote: 'خلال 3 ايام' }, validUntil: { ...never, inHours: 48, quote: '48 ساعة' }, paymentTerms: says('الدفع كاش', {}) ?? { quote: null },
    }
    send(response, [{ text: JSON.stringify(answer) }])
  })
}).listen(7182, '127.0.0.1')
