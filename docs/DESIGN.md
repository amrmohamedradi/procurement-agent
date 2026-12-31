# Design

## Who and where

A manager in a bright office, between two phone calls, deciding on one purchase in about a minute. They are used to printing the comparison and marking the winner with a highlighter. A procurement officer types quotes for long stretches. A site engineer uses a phone.

So: a light page, dark ink, dense but calm tables, and one highlighter colour.

## Rules

- **Yellow (`marker`) means "recommended" and nothing else.** The logo is the only exception. Warnings are orange-brown, errors and late dates are red, and each also has words.
- Actions are ink-coloured. One primary button per decision.
- Lists and tables use lines, not cards. Only the manager's decision has a box.
- No gradients, glass, decorative icons, or pop-up windows. Confirmations and forms open in place.
- Approving takes two steps and says that it cannot be undone.
- A value the supplier did not state is shown as "Not stated", never as zero or a blank.
- The price chart uses one colour. It answers "is this price normal", so choosing a supplier darkens theirs and fades the rest. The same numbers are in a table below it.
- A supplier's file is shown before the text the AI copied from it, because only the file can be trusted.
- Never round money silently. Piastres are shown when there are any.
- Touch targets are at least 44 px, focus is always visible, and reduced motion is respected.

## Language

- Arabic is the default, right to left. Use logical classes (`ms-`, `text-start`), never left or right.
- Interface text is simple Egyptian Arabic in `web/src/i18n.tsx`. A missing translation does not compile.
- Digits are Western in both languages, to match quotes and Excel.
- Wrap names and supplier text in `<bdi>`, inside another element, or mixed Arabic and English text lines up on the wrong side.
- The server's errors are in English. `i18n.tsx` turns them into text for the user.

Colours are in `web/src/styles.css`. The font is Thmanyah Sans, with IBM Plex Sans Arabic as the fallback. Digits, commas and points always come from IBM Plex, because Thmanyah's tiny comma makes an amount easy to misread. The Thmanyah files must never be committed: see `web/fonts/README.md`.
