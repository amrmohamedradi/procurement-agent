# How the AI reads a quote

An officer pastes a supplier's message. Gemini copies the terms into a fixed form, our code checks them, and the officer corrects and saves. The AI saves nothing except a line in the history.

## Who does what

| Step | Done by |
|---|---|
| Find each term and quote the exact words it came from | Gemini |
| Check that the words are in the message and support the value | `Evidence.cs` |
| Turn "in 3 days", "Thursday" or "15/1" into a date | `QuoteReader.cs` |
| Correct the form and save the quote | A person |

We do not ask the model how sure it is, because a wrong answer often sounds sure. A field goes to a person to check when:

- the quoted words are not in the message, or do not support the value (the field is emptied);
- the words can mean two things: `43.500`, "42 ونص", a price written only in words, working days (the value is kept);
- delivery is priced per tonne, because we store one amount for the order (the field is emptied).

A term that the message does not state stays empty.

## Malicious messages

- The model gets no tools here. Its only possible output is the form, and any extra field makes the answer invalid.
- The message is sent apart from the instructions.
- Reading creates no quote, draft or order. A database test proves it.
- The evidence check is not enough alone: an attacker can write "delivery is free" as an instruction, and those words are then in the message. So the choice of model matters, and a person still reviews.

## Failure, cost and privacy

- A busy or silent Gemini is asked twice. An answer in the wrong shape is also asked for once more. After that the officer fills in the form.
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
- The model does not always answer the same way twice.
- The bigger free models did not answer within 45 seconds, so they were not measured.

## Changing the instructions or the model

```powershell
dotnet run --project tools/Mowared.Evaluation -- gemini-3.5-flash-lite tune   # only the 20 tuning messages, 1.5 minutes
dotnet run --project tools/Mowared.Evaluation -- gemini-3.5-flash-lite        # all, 5 minutes
```

The replies are saved in `replies/`, so tests and CI measure accuracy without a key. If the instructions change, the tests fail until this runs again. Improve the instructions with the `tune` messages only, or the held-out number stops meaning anything.

Your own key, once: `dotnet user-secrets set Gemini:ApiKey <key> --project src/Mowared.Api`
