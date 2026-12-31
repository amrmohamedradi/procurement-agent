/**
 * Thmanyah Sans may not be put in a public repository, so its files are optional: see fonts/README.md.
 * Without them the list is empty and the page keeps IBM Plex Sans Arabic.
 */
const files = import.meta.glob<string>('../fonts/**/*{Regular,Medium,Bold}.{woff2,otf,ttf}', { eager: true, query: '?url', import: 'default' })
const weights: Record<string, string> = { regular: '400', medium: '500', bold: '700' }

/**
 * Everything except % + , - . / 0-9 and the Arabic comma. Thmanyah's comma is so small that 1,491,228.07 reads like
 * 1.491.228.07, and its digits have different widths, so amounts would not line up. Those come from IBM Plex.
 */
const letters = 'U+0-24, U+26-2A, U+3A-60B, U+60D-10FFFF'

/** "thmanyah-sans-Bold.woff2" is 700. The serif families and weights we do not use are skipped. */
function sansWeight(path: string) {
  const name = path.split('/').pop()!.toLowerCase().replace(/[\s_-]/g, '')
  return weights[/^thmanyahsans(\w+)\./.exec(name)?.[1] ?? '']
}

for (const [path, url] of Object.entries(files)) {
  const weight = sansWeight(path)
  // If a file is broken, the fallback font stays.
  if (weight) new FontFace('Thmanyah Sans', `url("${url}")`, { weight, unicodeRange: letters }).load().then((face) => document.fonts.add(face), console.warn)
}
