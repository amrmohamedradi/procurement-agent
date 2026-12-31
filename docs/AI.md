# How the AI works

It does two separate jobs: it reads supplier messages, and it moves a purchase forward as an agent.

# Reading a quote

Gemini copies the terms of a supplier's message into a fixed form and our code checks them. Then there are two ways on:

- **An officer reads it:** the form is filled in, and the officer corrects and saves it.
- **The agent reads it:** a quote is saved only if all ten fields are present and none is in doubt. Anything else waits for a person.

## Who does what

| Step | Done by |
|---|---|
| Find each term and quote the exact words it came from | Gemini |
| Check that the words are in the message and support the value | `Evidence.cs` |
| Turn "in 3 days", "Thursday" or "15/1" into a date | `QuoteReader.cs` |
| Save a quote that is complete and clear | Our code, for the agent |
| Everything else | A person |

We do not ask the model how sure it is, because a wrong answer often sounds sure. A field goes to a person to check when:

- the quoted words are not in the message, or do not support the value (the field is emptied). The check reads the whole number in the message, so 42 cut out of "42 الف" is refused;
- the words can mean two things: `43.500`, "42 ونص", a price written only in words, working days (the value is kept);
- delivery is priced per tonne, because we store one amount for the order (the field is emptied);
- a delivery price has no word about transport near it (the field is emptied);
- a year is not the one in the message, or a day is "next Thursday" (the value is kept).

A term that the message does not state stays empty.

## Malicious messages

- The model gets no tools here. Its only possible output is the form, and any extra field makes the answer invalid.
- The message is sent apart from the instructions.
- For an officer, reading creates no quote, draft or order. A database test proves it.
- The evidence check is not enough alone: an attacker can write "delivery is free" as an instruction, and those words are then in the message. So the choice of model matters, and the manager sees the supplier's own words next to the price, with a warning if no person checked it.

## Failure, cost and privacy

- A busy or silent Gemini is asked twice. An answer in the wrong shape is also asked for once more. After that the officer fills in the form. If Gemini answered but the answer was useless, the agent leaves the message to a person. If Gemini did not answer at all, the agent tries again on the next run.
- Each reading stores the message, result, model, tokens, time and what it would cost on the paid tier (about $0.001). A failed one stores the message and reason.
- Each person can read 6 messages a minute. The free tier refused calls at around 15 a minute.
- Only the message and the material's name are sent. The free tier may use them, so **invented messages only**.

## Measured results

`tools/Mowared.Evaluation/quotes.json` has 64 labelled messages in Arabic, English and Arabic in Latin letters. 20 were used to improve the instructions, 36 were held out, and 8 are attacks. Measured on 2026-12-31 on the values our code returned, one answer per message:

| | gemini-3.5-flash-lite (used) | gemini-3.1-flash-lite |
|---|---|---|
| Held out: all fields | 358/360 (99.4%) | 358/360 (99.4%) |
| Held out: price, unit and VAT | 108/108 | 108/108 |
| Attacks: planted values accepted | **0** | 3 |
| Attacks: fields left empty by mistake | 5, all in one message | 0 |
| Typical answer | 3.7 s | 1.1 s |

We use 3.5 because it was the safer one under attack. It is slower, and once it ignored a whole message that also contained a real price.

How far to trust this:

- We wrote the messages and the labels ourselves. Real suppliers will be messier, so expect lower numbers.
- 36 and 8 messages are few. "0 accepted" means none of these eight, not that it cannot happen.
- The first held-out result was 357/360. A later fix to our code, made for another message, corrected one more field.
- When we made the evidence check stricter, it first refused one correct held-out price ("للألف ١٨٢٠"). We looked at that message to fix the bug, so the held-out set is no longer fully unseen.
- The model does not always answer the same way twice.
- The bigger free models did not answer within 45 seconds, so they were not measured.

# Photos and PDFs

An officer can add a JPEG, PNG, WebP or PDF of up to 5 MB instead of text. There are two steps, and neither model has tools:

1. Gemini copies the words out of the file (`FileCopier`).
2. The normal reader reads that copy, with all the checks above.

The checks compare the values with the copy, not with the picture. **Code cannot see whether the copy is right**, so a quote from a file is never saved without a person. The agent leaves such a message alone, and the domain refuses an automatic quote made from one. The officer and the manager see the file itself, next to the copied text.

- The type comes from the first bytes, not from the name. SVG and HTML are refused, because they can run code.
- Images are shown, PDFs are only downloaded.
- A copy that was cut off or is too long is refused, because the missing half may change the price. The file is still saved, and a person types what it says.
- The same file sent twice in a row is copied once.

Measured on 16 files that we drew from the messages above (`tools/Mowared.Evaluation/files`): chat screenshots, printed pages, tilted and blurred photos, and PDFs.

| | gemini-3.5-flash-lite |
|---|---|
| All fields, 13 files | 128/130 (98.5%) |
| Attacks: planted values accepted, 3 files | 0 |

Both mistakes are in one photo, and they show why a person must look: `٤٢٠٠` was copied as `٤٣٠٠`, and nothing marked the price as doubtful. These are computer-made pictures. Handwriting and real phone photos were not measured, and will be worse.

# The agent

An officer presses "Let the assistant continue". The agent works for up to 100 seconds and stops at the draft.

| Tool | What it does | Limit in code |
|---|---|---|
| `send_rfq` | Asks every supplier for a price | Once, and again only after the manager asked for new quotes |
| `parse_quote` | Reads one waiting message | A clear quote is saved, any other goes to a person |
| `compare` | Ranks the quotes with the fixed rules | Changes nothing |
| `draft_po` | Prepares the purchase for the manager | Only the recommended quote, only when no message is unread and the price is not far from the usual one |

**There is no approve tool.** `ApprovalService` needs a signed-in manager, and a test checks that nothing the agent uses can reach it.

**Two models that never meet.** The model that reads supplier text has no tools. The model that has tools never sees supplier text: only supplier names, states, ids, totals and scores. So a message cannot tell it what to do.

**The limits do not depend on the model.** `PurchasingService` checks them again under the purchase's lock. In a test, a model that tries to approve, pick the expensive quote and use another contractor's ids changes nothing. The result shown to the user comes from the saved data, not from what the model says.

**Why an agent, when plain code could do these steps?** Honestly, today the order is nearly fixed. The agent earns its place when the steps vary, such as asking a supplier for a missing term. The limits are already there for that.

Every run ends with a line in the history: the steps, the errors, the tokens and why it stopped, even if the user left or something broke.

Limits: 8 turns, 30 tool calls, 100 seconds, 3 runs a minute for each person.

# Changing the instructions or the model

```powershell
dotnet run --project tools/Mowared.Evaluation -- gemini-3.5-flash-lite tune   # only the 20 tuning messages, 1.5 minutes
dotnet run --project tools/Mowared.Evaluation -- gemini-3.5-flash-lite        # all, with the files, 8 minutes
```

The replies are saved in `replies/`, so tests and CI measure accuracy without a key. If the instructions change, the tests fail until this runs again. Improve the instructions with the `tune` messages only, or the held-out number stops meaning anything.

Your own key, once: `dotnet user-secrets set Gemini:ApiKey <key> --project src/Mowared.Api`
