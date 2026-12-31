// Stands in for Google in the browser tests: same address and shape, fixed answers, no key and no network.
import { createServer } from 'node:http'

const nothing = { value: null, quote: null }
const never = { day: null, month: null, year: null, inDays: null, inHours: null, weekday: null, quote: null }

createServer((request, response) => {
  if (request.method !== 'POST') return response.end('ok')
  let body = ''
  request.on('data', (part) => { body += part })
  request.on('end', () => {
    const message = JSON.parse(body).contents[0].parts[0].text
    if (message.includes('BROKEN')) { response.statusCode = 400; return response.end('{}') }
    const answer = {
      unitPrice: { value: 950, quote: 'الطن ب 950 جنيه' }, currency: { value: 'EGP', quote: '950 جنيه' }, priceUnit: { value: 'Tonne', quote: 'الطن' },
      priceIncludesVat: nothing, quantity: { value: 10, quote: '10 طن' }, quantityUnit: { value: 'Tonne', quote: '10 طن' },
      // Not in the message. The server must refuse it.
      deliveryCost: { value: 0, perUnit: false, quote: 'النقل مجاني' },
      deliveryDate: { ...never, inDays: 3, quote: 'خلال 3 ايام' }, validUntil: { ...never, inHours: 48, quote: '48 ساعة' }, paymentTerms: { quote: null },
    }
    response.setHeader('Content-Type', 'application/json')
    response.end(JSON.stringify({ candidates: [{ content: { parts: [{ text: JSON.stringify(answer) }] } }], usageMetadata: { promptTokenCount: 1, candidatesTokenCount: 1 } }))
  })
}).listen(7182, '127.0.0.1')
