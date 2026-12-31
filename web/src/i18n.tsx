import { createContext, use, useEffect, useMemo, useState, type ReactNode } from 'react'
import { ApiError, type Unit } from './api'

const en = {
  app: 'Mowared', loading: 'Loading', retry: 'Try again', cancel: 'Cancel', save: 'Save', optional: 'optional', back: 'All requests',
  skip: 'Skip to content', otherLanguage: 'العربية',
  requests: 'Requests', catalogue: 'Suppliers and materials', team: 'Team', signOut: 'Sign out', signOutFailed: 'You are still signed in. Check the connection and sign out again.',
  signIn: 'Sign in', email: 'Email', password: 'Password', signInHelp: 'Compare supplier quotes and approve purchases.',
  demoTitle: 'Try it', demoHelp: 'This is a demo. Suppliers and prices are invented. Everyone can see what you write, so do not enter real information. It starts over every night.',
  demoSiteEngineer: 'Asks for materials', demoProcurementOfficer: 'Collects quotes with the assistant', demoManager: 'Approves or refuses', ownAccount: 'Or use an account',
  wrongLogin: 'Email or password is incorrect.', tooMany: 'Too many attempts. Wait a minute, then try again.',
  SiteEngineer: 'Site engineer', ProcurementOfficer: 'Procurement officer', Manager: 'Manager',
  Kilogram: 'kg', Tonne: 'tonnes', CementBag50Kg: '50 kg bags', Piece: 'pieces', ThousandPieces: 'thousand pieces', CubicMetre: 'm³',
  per_Kilogram: 'per kg', per_Tonne: 'per tonne', per_CementBag50Kg: 'per 50 kg bag', per_Piece: 'per piece', per_ThousandPieces: 'per thousand', per_CubicMetre: 'per m³',
  New: 'Not sent yet', CollectingQuotes: 'Collecting quotes', AwaitingDecision: 'Waiting for the manager', Ordered: 'Ordered', Delivered: 'Delivered',
  newRequest: 'New request', needsYou: 'Waiting for you', inProgress: 'In progress', finished: 'Delivered', noRequests: 'No requests yet',
  noRequestsHelp: 'A request says what a site needs and by when. Suppliers are asked for prices after that.',
  nothingWaiting: 'Nothing is waiting for you.', showAll: 'Show all ({n})', site: 'Site', material: 'Material', quantity: 'Quantity', unit: 'Unit',
  neededBy: 'Needed by', requestedBy: 'Requested by', sendRequest: 'Create request', noCatalogue: 'Add a site and a material first. A procurement officer can do this.',
  decide: 'Your decision', waitingManager: 'Waiting for the manager to decide', buyFrom: 'Buy from', total: 'Total to pay', includesVat: 'VAT and delivery included',
  goods: 'Goods before VAT', vat: 'VAT', delivery: 'Delivery', free: 'Free', arrives: 'Arrives', payment: 'Payment', validity: 'Quote valid for', expired: 'Expired',
  cheapest: 'Lowest cost', moreThanCheapest: '{x} more than the lowest', onTime: 'On time', beforeNeeded: '{d} before you need it', onNeeded: 'On the day you need it',
  afterNeeded: '{d} after you need it', record: 'Delivered on time', recordOf: '{a} of {b}', noRecord: 'No history yet',
  approve: 'Approve {x}', approveAsk: 'Approve this purchase? An order is created and this cannot be undone.', approveYes: 'Yes, approve', anotherRound: 'Ask for new quotes', reject: 'Reject',
  note: 'Note', notRecommended: 'This is not the recommended quote. {s} scored higher.', draftStale: 'The supplier sent a newer quote, so this one cannot be approved.',
  draftProblem: 'This quote can no longer be approved:', expiresSoon: 'This quote expires soon.',
  compare: 'Compare quotes', supplier: 'Supplier', score: 'Score', details: 'Details', recommended: 'Recommended', cannotCompare: 'Cannot be compared yet',
  whyScore: 'How the score is calculated', scoreCost: 'Cost', scoreReliability: 'On-time record', scoreDelivery: 'Delivery date', scoreHelp: 'Fixed rules, no AI. A new supplier starts at 50 for the on-time record.',
  weight: 'weight', points: 'points', price: 'Price', priceWithVat: 'VAT included', priceWithoutVat: 'before VAT', vatUnknown: 'VAT not stated', notStated: 'Not stated', offeredQuantity: 'Quantity offered',
  prepare: 'Send to the manager', prepareHelp: 'The manager still has to approve.', noQuotes: 'No quotes yet', noQuotesHelp: 'Record each supplier’s answer below. The comparison appears here.',
  suppliersAsked: 'Suppliers asked', round: 'Round {n}', noAnswer: 'No answer yet', answered: 'Answered', recordQuote: 'Record quote', correctQuote: 'Record a newer quote',
  askSuppliers: 'Ask suppliers for prices', askSuppliersHelp: 'Every supplier that sells this material gets the request. Sending is simulated for now.', askAgain: 'Ask for another round',
  quoteHelp: 'Leave a field empty if the supplier did not say. Do not guess.', unitPrice: 'Unit price', priceUnit: 'Priced', currency: 'Currency', vatQuestion: 'Does the price include VAT?', yes: 'Yes', no: 'No',
  deliveryCost: 'Delivery cost', deliveryCostHelp: 'Enter 0 if delivery is free.', deliveryDate: 'Delivery date', validUntil: 'Valid until', paymentTerms: 'Payment terms', saveQuote: 'Save quote',
  agentHelp: 'Asks suppliers, reads their messages, compares, and prepares a purchase for the manager. It cannot approve or buy.', agentRun: 'Let the assistant continue', agentWorking: 'The assistant is working, up to two minutes',
  agentUnfinished: 'The assistant stopped before it finished. What it did is saved. Try again in a minute.', agentNeedsPerson: 'Check these suppliers’ messages yourself, then the assistant can continue: {list}.',
  agentWaiting: 'Waiting for suppliers. When an answer arrives, paste it below.', agentYourTurn: 'The assistant has nothing more to do here. The next step is yours.',
  agentOddPrice: 'The best price is far from the usual one, so the assistant stopped. Check it, then send it to the manager yourself.',
  leaveToAgent: 'Leave it to the assistant', messageWaiting: 'Message not read yet', messageUnclear: 'Check: {list}',
  newMessage: 'Newer message from the supplier',
  newerMessage: 'The supplier wrote again after this price, so it cannot be approved now. Reject it or ask for new quotes.', errUnread: 'A message from this supplier has not been read yet. Close this form and open it again to see it.',
  messageUnreadable: 'The assistant could not read it. Read it yourself.',
  uncheckedPrice: 'The AI read this quote and no person has checked it. Compare it with the message.',
  readMessage: 'Read the message', message: 'Supplier’s message', messageHelp: 'Read the message to fill in the form and save it yourself. Or leave it to the assistant, which saves clear quotes on its own.', messagePrivacy: 'The text is sent to Google Gemini, which may keep it. Use invented messages only, no real customer data.',
  readDone: 'The form is filled in. Compare it with the message before you save.', readCheck: 'Fields to check first: {list}.', readNothing: 'The message states no terms. Fill in what you know, or ask the supplier.',
  checkValue: 'Check this: “{q}”', checkEmpty: 'Unclear in the message. Check it yourself.', fromMessage: 'From the message: “{q}”', errRead: 'The message could not be read. Fill in the form yourself, or try again in a minute.',
  order: 'Order', approvedBy: 'Approved by', recordDelivery: 'Record delivery', deliveredOn: 'Delivered on', deliveryHelp: 'The date goes into the supplier’s on-time record.',
  waitingDelivery: 'Waiting for delivery', earlier: 'Earlier decisions', Approved: 'Approved', Rejected: 'Rejected', AnotherRound: 'New quotes requested',
  history: 'History', historyHelp: 'Every step, who did it and when. It cannot be changed.', download: 'Download', agent: 'AI assistant', system: 'System',
  'request.created': 'Created the request', 'rfq.sent': 'Asked suppliers for prices, round {round}', 'quote.recorded': 'Recorded a quote from {supplier}', 'draft.created': 'Sent a purchase to the manager',
  'message.received': 'Added a message from {supplier}', 'quote.needs_person': 'Left the message from {supplier} for a person to check', 'agent.started': 'Started the assistant', 'agent.finished': 'Stopped working',
  'quote.read': 'Read a message from {supplier} with AI', 'quote.read_failed': 'Could not read a message from {supplier} with AI',
  'draft.decided': 'Decision: {kind}', 'delivery.recorded': 'Recorded the delivery',
  engineerProgress: 'Progress', suppliers: 'Suppliers', materials: 'Materials', sites: 'Sites', addSupplier: 'Add supplier', addMaterial: 'Add material', addSite: 'Add site', name: 'Name', contact: 'Email or phone', sells: 'Sells',
  code: 'Code', nameAr: 'Arabic name', nameEn: 'English name', address: 'Address', chooseOne: 'Choose at least one material.', none: 'None yet',
  addUser: 'Add person', role: 'Role', passwordHelp: 'At least 12 characters.', deactivate: 'Deactivate', deactivateAsk: 'This signs them out now. Deactivate?', inactive: 'Inactive', you: 'you',
  quotesReceived: 'Quotes received',
  MissingPrice: 'no price', MissingCurrency: 'no currency', MissingPriceUnit: 'no price unit', MissingVat: 'VAT not stated', MissingQuantity: 'no quantity', MissingDeliveryCost: 'no delivery cost',
  MissingDeliveryDate: 'no delivery date', MissingValidity: 'no expiry date', MissingPaymentTerms: 'no payment terms', NotInEgp: 'not in EGP', Expired: 'expired', DeliveryDatePassed: 'delivery date has passed',
  WrongUnit: 'unit does not fit this material', QuantityTooSmall: 'does not cover the quantity', UnusableTotal: 'total is not usable',
  errNetwork: 'Cannot reach the server. Check that it is running, then try again.', errDatabase: 'The database is not available. Try again in a moment.', errConflict: 'Something changed since you opened this page. It is now up to date, so check it and try again.',
  errNotFound: 'This was not found.', errForbidden: 'Your role cannot do this.', errInput: 'The server did not accept these values. Check them and try again.', errServer: 'Something went wrong on the server. Nothing was saved.',
  errNoSupplier: 'No supplier sells this material. Add one first.', errDuplicateCode: 'This material code is already in use.', errDuplicateEmail: 'This email is already in use.', errDateEarly: 'The delivery cannot be before the order or in the future.',
  prices: 'Prices', pricesHelp: 'What suppliers quoted for one unit, before VAT and delivery, in the last six months.', allSuppliers: 'All suppliers', showSupplier: 'Highlight a supplier',
  noPrices: 'No prices yet', noPricesHelp: 'Quotes in EGP with a clear unit and VAT appear here.', marketNow: 'Usual price now: {x} {unit}', marketFrom: 'The middle of {n} quotes in the last {d} days. The shaded area is 10% around it.',
  marketFew: 'Fewer than three quotes in the last 30 days, so there is no usual price to compare with.', date: 'Date', seeRequest: 'Open the request', chartLabel: 'Prices over time. The same numbers are in the table below.',
  marketCheck: 'Compared with the last {d} days', priceAbove: '{p} above the usual price.', priceBelow: '{p} below the usual price.', sameAsMarket: 'Exactly the usual price.', marketIs: 'The usual price is {x} {unit} before VAT, from {n} quotes in {d} days.',
  alerts: 'Alerts', DeliveryOverdue: '{s} is late. Delivery was due {d}.', DraftExpired: 'The quote from {s} expired before the manager decided.', DraftExpiring: 'The quote from {s} is with the manager and ends in {left}.',
  MessageNeedsPerson: 'The message from {s} needs your check.', MessageWaiting: 'The message from {s} has not been read yet.', PriceFar: 'The price from {s} is {p} above the usual.', PriceFarBelow: 'The price from {s} is {p} below the usual. Check it for a mistake.',
  QuoteExpiring: 'The quote from {s} ends in {left}.', renewal: 'Asked to renew',
  addFile: 'Add a photo or PDF', otherFile: 'Another file', writeInstead: 'Paste text instead', supplierFile: 'Supplier’s file', fileText: 'Text the AI copied from the file. It may contain mistakes.', fileAlt: 'The supplier’s quote',
  openFile: 'Open full size', downloadFile: 'Download the file', fileUnread: 'The file is saved, but the AI could not read it. Open it and fill in the form yourself.', fileWaiting: 'Sent a file. Check it yourself.',
  fileCompare: 'Compare every number with the file itself. The AI can misread a digit, and the assistant never saves these for you.', errFile: 'Choose a JPEG, PNG or WebP image, or a PDF, of at most 5 MB.',
  'rfq.renewed': 'Asked {supplier} to renew the price before it expires', 'file.copied': 'Copied the text of a file from {supplier} with AI', 'file.copy_failed': 'Could not read a file from {supplier} with AI',
  pageNotFound: 'This page does not exist.',
}
export type Key = keyof typeof en

const ar: Record<Key, string> = {
  app: 'موارد', loading: 'جارٍ التحميل', retry: 'حاول تاني', cancel: 'إلغاء', save: 'حفظ', optional: 'اختياري', back: 'كل الطلبات',
  skip: 'انتقل للمحتوى', otherLanguage: 'English',
  requests: 'الطلبات', catalogue: 'الموردين والمواد', team: 'الفريق', signOut: 'خروج', signOutFailed: 'لسه ما خرجتش من حسابك. راجع الاتصال واضغط خروج تاني.',
  signIn: 'دخول', email: 'الإيميل', password: 'كلمة السر', signInHelp: 'قارن عروض الموردين ووافق على المشتريات.',
  demoTitle: 'جرّب بنفسك', demoHelp: 'دي نسخة للتجربة. الموردين والأسعار مش حقيقيين. أي حاجة تكتبها غيرك هيشوفها، فما تكتبش بيانات حقيقية. كل حاجة بترجع من الأول كل ليلة.',
  demoSiteEngineer: 'بيطلب المواد', demoProcurementOfficer: 'بيجمع العروض مع المساعد', demoManager: 'بيوافق أو يرفض', ownAccount: 'أو ادخل بحساب',
  wrongLogin: 'الإيميل أو كلمة السر غلط.', tooMany: 'محاولات كتير. استنى دقيقة وحاول تاني.',
  SiteEngineer: 'مهندس موقع', ProcurementOfficer: 'موظف مشتريات', Manager: 'مدير',
  Kilogram: 'كيلو', Tonne: 'طن', CementBag50Kg: 'شيكارة 50 كيلو', Piece: 'قطعة', ThousandPieces: 'ألف قطعة', CubicMetre: 'متر مكعب',
  per_Kilogram: 'للكيلو', per_Tonne: 'للطن', per_CementBag50Kg: 'للشيكارة', per_Piece: 'للقطعة', per_ThousandPieces: 'للألف', per_CubicMetre: 'للمتر المكعب',
  New: 'لسه ما اتبعتش', CollectingQuotes: 'بنجمع العروض', AwaitingDecision: 'في انتظار المدير', Ordered: 'تم الشراء', Delivered: 'اتسلّم',
  newRequest: 'طلب جديد', needsYou: 'محتاج منك', inProgress: 'شغالين عليه', finished: 'اتسلّم', noRequests: 'مفيش طلبات لسه',
  noRequestsHelp: 'الطلب بيقول الموقع محتاج إيه وإمتى. بعده بنطلب الأسعار من الموردين.',
  nothingWaiting: 'مفيش حاجة مستنياك.', showAll: 'اعرض الكل ({n})', site: 'الموقع', material: 'المادة', quantity: 'الكمية', unit: 'الوحدة',
  neededBy: 'مطلوب قبل', requestedBy: 'صاحب الطلب', sendRequest: 'إنشاء الطلب', noCatalogue: 'لازم موقع ومادة الأول. موظف المشتريات يقدر يضيفهم.',
  decide: 'قرارك', waitingManager: 'في انتظار قرار المدير', buyFrom: 'الشراء من', total: 'إجمالي الدفع', includesVat: 'شامل الضريبة والنقل',
  goods: 'البضاعة قبل الضريبة', vat: 'الضريبة', delivery: 'النقل', free: 'مجاني', arrives: 'الوصول', payment: 'الدفع', validity: 'العرض ساري لمدة', expired: 'انتهى',
  cheapest: 'أقل تكلفة', moreThanCheapest: 'أغلى من الأقل بـ {x}', onTime: 'في الميعاد', beforeNeeded: 'بدري عن الميعاد {d}', onNeeded: 'في نفس يوم الميعاد',
  afterNeeded: 'متأخر عن الميعاد {d}', record: 'التسليم في الميعاد', recordOf: '{a} من {b}', noRecord: 'مفيش سجل لسه',
  approve: 'موافقة على {x}', approveAsk: 'توافق على الشراء؟ هيتعمل أمر شراء ومش هينفع ترجع فيه.', approveYes: 'أيوه، موافق', anotherRound: 'اطلب عروض جديدة', reject: 'رفض',
  note: 'ملاحظة', notRecommended: 'ده مش العرض المرشح. تقييم {s} أعلى.', draftStale: 'المورد بعت عرض أحدث، فالعرض ده ما ينفعش يتوافق عليه.',
  draftProblem: 'العرض ده ما بقاش ينفع يتوافق عليه:', expiresSoon: 'العرض قرب ينتهي.',
  compare: 'مقارنة العروض', supplier: 'المورد', score: 'التقييم', details: 'التفاصيل', recommended: 'المرشح', cannotCompare: 'لسه ما ينفعش يتقارن',
  whyScore: 'التقييم اتحسب إزاي', scoreCost: 'التكلفة', scoreReliability: 'الالتزام بالمواعيد', scoreDelivery: 'ميعاد التسليم', scoreHelp: 'قواعد ثابتة من غير ذكاء اصطناعي. المورد الجديد بيبدأ من 50 في الالتزام.',
  weight: 'الوزن', points: 'نقطة', price: 'السعر', priceWithVat: 'شامل الضريبة', priceWithoutVat: 'قبل الضريبة', vatUnknown: 'الضريبة مش مذكورة', notStated: 'مش مذكور', offeredQuantity: 'الكمية المعروضة',
  prepare: 'ابعت للمدير', prepareHelp: 'المدير لسه لازم يوافق.', noQuotes: 'مفيش عروض لسه', noQuotesHelp: 'سجّل رد كل مورد تحت، والمقارنة هتظهر هنا.',
  suppliersAsked: 'الموردين اللي سألناهم', round: 'جولة {n}', noAnswer: 'لسه ما ردّش', answered: 'وصل رده', recordQuote: 'سجّل العرض', correctQuote: 'سجّل عرض أحدث',
  askSuppliers: 'اطلب أسعار من الموردين', askSuppliersHelp: 'الطلب بيروح لكل مورد بيبيع المادة دي. الإرسال تجريبي حاليًا.', askAgain: 'اطلب جولة تانية',
  quoteHelp: 'سيب الخانة فاضية لو المورد ما قالش. ما تخمنش.', unitPrice: 'سعر الوحدة', priceUnit: 'السعر محسوب', currency: 'العملة', vatQuestion: 'السعر شامل الضريبة؟', yes: 'أيوه', no: 'لأ',
  deliveryCost: 'تكلفة النقل', deliveryCostHelp: 'اكتب 0 لو النقل مجاني.', deliveryDate: 'ميعاد التسليم', validUntil: 'ساري لحد', paymentTerms: 'شروط الدفع', saveQuote: 'حفظ العرض',
  agentHelp: 'بيطلب الأسعار، ويقرا رسايل الموردين، ويقارن، ويجهّز الشراء للمدير. ما يقدرش يوافق ولا يشتري.', agentRun: 'خلّي المساعد يكمل', agentWorking: 'المساعد شغال، ممكن ياخد دقيقتين',
  agentUnfinished: 'المساعد وقف قبل ما يخلص. اللي عمله محفوظ. حاول تاني بعد دقيقة.', agentNeedsPerson: 'راجع رسايل الموردين دول بنفسك، وبعدها المساعد يقدر يكمل: {list}.',
  agentWaiting: 'مستنيين ردود الموردين. لما رد يوصل، الزقه تحت.', agentYourTurn: 'المساعد خلص اللي يقدر عليه هنا. الخطوة الجاية عليك.',
  agentOddPrice: 'أفضل سعر بعيد عن السعر المعتاد، فالمساعد وقف. راجعه، ولو مظبوط ابعته للمدير بنفسك.',
  leaveToAgent: 'سيبها للمساعد', messageWaiting: 'رسالته لسه ما اتقرتش', messageUnclear: 'راجع: {list}',
  newMessage: 'رسالة أحدث من المورد',
  newerMessage: 'المورد كتب رسالة تانية بعد السعر ده، فمش هينفع توافق عليه دلوقتي. ارفضه أو اطلب عروض جديدة.', errUnread: 'في رسالة من المورد ده لسه ما اتقرتش. اقفل النموذج وافتحه تاني عشان تشوفها.',
  messageUnreadable: 'المساعد ما قدرش يقراها. اقراها بنفسك.',
  uncheckedPrice: 'الذكاء الاصطناعي قرا العرض ده ومحدش راجعه. قارنه بالرسالة.',
  readMessage: 'اقرأ الرسالة', message: 'رسالة المورد', messageHelp: '«اقرأ الرسالة» بيملا الخانات وإنت تحفظ. «سيبها للمساعد» بيحفظ العرض الواضح لوحده.', messagePrivacy: 'النص بيتبعت لـ Google Gemini وممكن يحتفظ بيه. استخدم رسايل متألفة بس، من غير بيانات عملاء حقيقية.',
  readDone: 'الخانات اتملت. قارنها بالرسالة قبل ما تحفظ.', readCheck: 'راجع دول الأول: {list}.', readNothing: 'الرسالة مفيهاش شروط واضحة. املا اللي تعرفه أو اسأل المورد.',
  checkValue: 'راجع دي: «{q}»', checkEmpty: 'مش واضحة في الرسالة. راجعها بنفسك.', fromMessage: 'من الرسالة: «{q}»', errRead: 'ما قدرناش نقرا الرسالة. املا الخانات بنفسك، أو حاول تاني بعد دقيقة.',
  order: 'أمر الشراء', approvedBy: 'وافق عليه', recordDelivery: 'سجّل التسليم', deliveredOn: 'اتسلّم يوم', deliveryHelp: 'التاريخ بيدخل في سجل التزام المورد.',
  waitingDelivery: 'في انتظار التسليم', earlier: 'قرارات سابقة', Approved: 'موافقة', Rejected: 'مرفوض', AnotherRound: 'طلب عروض جديدة',
  history: 'السجل', historyHelp: 'كل خطوة، مين عملها وإمتى. السجل ما بيتغيرش.', download: 'تحميل', agent: 'المساعد الذكي', system: 'النظام',
  'request.created': 'أنشأ الطلب', 'rfq.sent': 'طلب أسعار من الموردين، جولة {round}', 'quote.recorded': 'سجّل عرض من {supplier}', 'draft.created': 'بعت عملية شراء للمدير',
  'message.received': 'ضاف رسالة من {supplier}', 'quote.needs_person': 'ساب رسالة {supplier} لحد يراجعها', 'agent.started': 'شغّل المساعد', 'agent.finished': 'وقف الشغل',
  'quote.read': 'قرا رسالة من {supplier} بالذكاء الاصطناعي', 'quote.read_failed': 'ما قدرش يقرا رسالة من {supplier} بالذكاء الاصطناعي',
  'draft.decided': 'القرار: {kind}', 'delivery.recorded': 'سجّل التسليم',
  engineerProgress: 'وصلنا لفين', suppliers: 'الموردين', materials: 'المواد', sites: 'المواقع', addSupplier: 'إضافة مورد', addMaterial: 'إضافة مادة', addSite: 'إضافة موقع', name: 'الاسم', contact: 'إيميل أو تليفون', sells: 'بيبيع',
  code: 'الكود', nameAr: 'الاسم بالعربي', nameEn: 'الاسم بالإنجليزي', address: 'العنوان', chooseOne: 'اختار مادة واحدة على الأقل.', none: 'مفيش لسه',
  addUser: 'إضافة شخص', role: 'الدور', passwordHelp: '12 حرف على الأقل.', deactivate: 'إيقاف الحساب', deactivateAsk: 'هيخرج من حسابه فورًا. توقفه؟', inactive: 'موقوف', you: 'إنت',
  quotesReceived: 'العروض اللي وصلت',
  MissingPrice: 'السعر مش مذكور', MissingCurrency: 'العملة مش مذكورة', MissingPriceUnit: 'وحدة السعر مش مذكورة', MissingVat: 'الضريبة مش مذكورة', MissingQuantity: 'الكمية مش مذكورة', MissingDeliveryCost: 'النقل مش مذكور',
  MissingDeliveryDate: 'ميعاد التسليم مش مذكور', MissingValidity: 'مدة السريان مش مذكورة', MissingPaymentTerms: 'شروط الدفع مش مذكورة', NotInEgp: 'مش بالجنيه', Expired: 'العرض انتهى', DeliveryDatePassed: 'ميعاد التسليم عدّى',
  WrongUnit: 'الوحدة ما تناسبش المادة', QuantityTooSmall: 'الكمية أقل من المطلوب', UnusableTotal: 'الإجمالي مش مظبوط',
  errNetwork: 'مش قادرين نوصل للسيرفر. اتأكد إنه شغال وحاول تاني.', errDatabase: 'الداتابيز مش متاحة. حاول تاني بعد شوية.', errConflict: 'فيه حاجة اتغيرت من ساعة ما فتحت الصفحة. حدّثناها، فراجعها وحاول تاني.',
  errNotFound: 'مش موجود.', errForbidden: 'دورك ما يسمحش بده.', errInput: 'السيرفر ما قبلش القيم دي. راجعها وحاول تاني.', errServer: 'حصلت مشكلة في السيرفر، وما اتحفظش حاجة.',
  errNoSupplier: 'مفيش مورد بيبيع المادة دي. ضيف مورد الأول.', errDuplicateCode: 'الكود ده مستخدم قبل كده.', errDuplicateEmail: 'الإيميل ده مستخدم قبل كده.', errDateEarly: 'التسليم ما ينفعش يبقى قبل الشراء أو في المستقبل.',
  prices: 'الأسعار', pricesHelp: 'أسعار الموردين للوحدة الواحدة، قبل الضريبة والنقل، في آخر ست شهور.', allSuppliers: 'كل الموردين', showSupplier: 'ركّز على مورد',
  noPrices: 'مفيش أسعار لسه', noPricesHelp: 'العروض اللي بالجنيه ووحدتها وضريبتها واضحين بتظهر هنا.', marketNow: 'السعر المعتاد دلوقتي: {x} {unit}', marketFrom: 'السعر اللي في النص من {n} عروض في آخر {d} يوم. المنطقة المظللة 10% حواليه.',
  marketFew: 'أقل من تلات عروض في آخر 30 يوم، فمفيش سعر معتاد نقارن بيه.', date: 'التاريخ', seeRequest: 'افتح الطلب', chartLabel: 'الأسعار مع الوقت. نفس الأرقام في الجدول تحت.',
  marketCheck: 'مقارنة بآخر {d} يوم', priceAbove: 'أعلى من السعر المعتاد بـ {p}.', priceBelow: 'أقل من السعر المعتاد بـ {p}.', sameAsMarket: 'نفس السعر المعتاد.', marketIs: 'السعر المعتاد {x} {unit} قبل الضريبة، من {n} عروض في {d} يوم.',
  alerts: 'تنبيهات', DeliveryOverdue: '{s} اتأخر في التسليم. ميعاده كان {d}.', DraftExpired: 'عرض {s} انتهى قبل ما المدير يقرر.', DraftExpiring: 'عرض {s} عند المدير وفاضل عليه {left}.',
  MessageNeedsPerson: 'رسالة {s} محتاجة مراجعتك.', MessageWaiting: 'رسالة {s} لسه ما اتقرتش.', PriceFar: 'سعر {s} أعلى من المعتاد بـ {p}.', PriceFarBelow: 'سعر {s} أقل من المعتاد بـ {p}. راجعه، ممكن يكون غلطة.',
  QuoteExpiring: 'عرض {s} فاضل عليه {left}.', renewal: 'طلب تجديد',
  addFile: 'ضيف صورة أو PDF', otherFile: 'ملف تاني', writeInstead: 'الزق نص بدل الملف', supplierFile: 'ملف المورد', fileText: 'النص اللي الذكاء الاصطناعي نقله من الملف. ممكن يكون فيه غلط.', fileAlt: 'عرض المورد',
  openFile: 'افتحه بالحجم الكامل', downloadFile: 'حمّل الملف', fileUnread: 'الملف اتحفظ، بس الذكاء الاصطناعي ما قدرش يقراه. افتحه واملا الخانات بنفسك.', fileWaiting: 'بعت ملف. راجعه بنفسك.',
  fileCompare: 'قارن كل رقم بالملف نفسه. الذكاء الاصطناعي ممكن يقرا رقم غلط، والمساعد عمره ما بيحفظ عروض الملفات لوحده.', errFile: 'اختار صورة JPEG أو PNG أو WebP، أو ملف PDF، بحد أقصى 5 ميجا.',
  'rfq.renewed': 'طلب من {supplier} يجدد السعر قبل ما ينتهي', 'file.copied': 'نقل نص ملف من {supplier} بالذكاء الاصطناعي', 'file.copy_failed': 'ما قدرش يقرا ملف من {supplier} بالذكاء الاصطناعي',
  pageNotFound: 'الصفحة دي مش موجودة.',
}

export type Language = 'ar' | 'en'
type Values = Record<string, string | number>

/** Arabic has its own word for two, and another for three to ten. */
const durations = {
  day: { en: ['day', 'days'], ar: ['يوم', 'يومين', 'أيام'] },
  hour: { en: ['hour', 'hours'], ar: ['ساعة', 'ساعتين', 'ساعات'] },
  minute: { en: ['minute', 'minutes'], ar: ['دقيقة', 'دقيقتين', 'دقايق'] },
} as const
function duration(language: Language, n: number, unit: keyof typeof durations) {
  if (language === 'en') return `${n} ${durations[unit].en[n === 1 ? 0 : 1]}`
  const [one, two, few] = durations[unit].ar
  if (n === 1) return one
  if (n === 2) return two
  return `${n} ${n % 100 >= 3 && n % 100 <= 10 ? few : one}`
}

/** The server speaks English. Known messages get their own text, the rest a clear general one. */
const knownErrors: [string, Key][] = [
  ['No supplier sells', 'errNoSupplier'], ['material code is already', 'errDuplicateCode'], ['email is already', 'errDuplicateEmail'],
  ['A delivery cannot be', 'errDateEarly'], ['newer quote since', 'draftStale'], ['could not be read', 'errRead'],
  ['has not been read yet', 'errUnread'], ['written again since', 'newerMessage'], ['The file must be', 'errFile'],
]
const errorKey = (error: unknown): Key => {
  if (!(error instanceof ApiError)) return 'errServer'
  const known = knownErrors.find(([text]) => error.detail.includes(text))
  if (known) return known[1]
  const byStatus: Record<number, Key> = { 0: 'errNetwork', 400: 'errInput', 403: 'errForbidden', 404: 'errNotFound', 409: 'errConflict', 429: 'tooMany', 503: 'errDatabase' }
  return byStatus[error.status] ?? 'errServer'
}

function create(language: Language) {
  const words = language === 'ar' ? ar : en
  // Western digits in both languages: they match supplier quotes and Excel.
  const locale = language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-GB'
  const number = new Intl.NumberFormat(locale, { maximumFractionDigits: 4 })
  const whole = new Intl.NumberFormat(locale, { maximumFractionDigits: 0 })
  const cents = new Intl.NumberFormat(locale, { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  const day = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
  const moment = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit', timeZone: 'Africa/Cairo' })
  const shortDay = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', timeZone: 'Africa/Cairo' })
  const t = (key: Key, values: Values = {}) => words[key].replace(/\{(\w+)\}/g, (_, name: string) => String(values[name] ?? ''))
  const currency = language === 'ar' ? 'جنيه' : 'EGP'
  return {
    language, t,
    number: (value: number) => number.format(value),
    /** Never hides piastres: a rounded total must not look exact. */
    money: (value: number) => `${(Number.isInteger(value) ? whole : cents).format(value)} ${currency}`,
    /** The hidden mark keeps "+" in front of the number in right-to-left text. */
    more: (value: number) => `\u200e+${(Number.isInteger(value) ? whole : cents).format(value)} ${currency}`,
    percent: (value: number) => `${number.format(Math.round(value * 1000) / 10)}%`,
    days: (n: number) => duration(language, n, 'day'),
    list: (items: string[]) => items.join(language === 'ar' ? '، ' : ', '),
    amount: (value: number, unit: Unit) => `${number.format(value)} ${words[unit]}`,
    day: (value: string) => day.format(new Date(`${value}T00:00:00Z`)),
    shortDay: (value: number) => shortDay.format(value),
    moment: (value: string) => moment.format(new Date(value)),
    error: (error: unknown) => t(errorKey(error)),
    left: (until: string, now: number) => {
      const minutes = Math.floor((Date.parse(until) - now) / 60_000)
      if (minutes < 0) return t('expired')
      if (minutes < 120) return duration(language, minutes, 'minute')
      return minutes < 2880 ? duration(language, Math.floor(minutes / 60), 'hour') : duration(language, Math.floor(minutes / 1440), 'day')
    },
  }
}

export type I18n = ReturnType<typeof create> & { toggle: () => void }
const Context = createContext<I18n | null>(null)

export function I18nProvider({ children }: { children: ReactNode }) {
  const [language, setLanguage] = useState<Language>(() => (localStorage.getItem('language') === 'en' ? 'en' : 'ar'))
  useEffect(() => {
    document.documentElement.lang = language
    document.documentElement.dir = language === 'ar' ? 'rtl' : 'ltr'
    document.title = language === 'ar' ? ar.app : en.app
    localStorage.setItem('language', language)
  }, [language])
  const value = useMemo(() => ({ ...create(language), toggle: () => setLanguage(language === 'ar' ? 'en' : 'ar') }), [language])
  return <Context value={value}>{children}</Context>
}

export function useI18n() {
  const value = use(Context)
  if (!value) throw new Error('I18nProvider is missing')
  return value
}
