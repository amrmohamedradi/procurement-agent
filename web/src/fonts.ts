/**
 * Thmanyah Sans may not be put in a public repository, so its files are optional: see fonts/README.md.
 * Without them the list is empty and the page keeps IBM Plex Sans Arabic.
 */
const files = import.meta.glob<string>('../fonts/*.{woff2,otf,ttf}', { eager: true, query: '?url', import: 'default' })
const weights: Record<string, string> = { regular: '400', medium: '500', bold: '700' }

/** "thmanyahsans-Bold.otf" is 700. The serif families and weights we do not use are skipped. */
function sansWeight(path: string) {
  const name = path.split('/').pop()!.toLowerCase().replace(/[\s_-]/g, '')
  return weights[/^thmanyahsans(\w+)\./.exec(name)?.[1] ?? '']
}

for (const [path, url] of Object.entries(files)) {
  const weight = sansWeight(path)
  // If a file is broken, the fallback font stays.
  if (weight) new FontFace('Thmanyah Sans', `url("${url}")`, { weight }).load().then((face) => document.fonts.add(face), console.warn)
}
