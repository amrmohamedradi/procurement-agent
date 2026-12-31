# How quotes are compared

Fixed rules in ordinary code: [`Comparison.cs`](../src/Mowared.Domain/Comparison.cs). The AI model never calculates or changes a score.

## 1. Which quotes count

The newest quote from each supplier. Older ones stay in the history.

A quote with any problem is shown with the reason, gets no score, and cannot be recommended or drafted. Problems are: a missing field, a currency other than EGP, an expired quote, a delivery date already in the past, a unit that does not fit the material, too small a quantity, or an unusable total.

## 2. Real cost

```
landed cost = goods before VAT + VAT + delivery
```

The requested quantity is converted to the unit the supplier priced in. If the price includes VAT, the VAT is taken out, not added again. Delivery is counted as quoted.

Example for 40 tonnes, with 14% VAT:

| | Price per tonne | Delivery | Landed cost |
|---|---|---|---|
| Ahram | 38,000 before VAT | 20,000 | 1,752,800 |
| Saeed | 42,500 with VAT | 0 | **1,700,000** |

Ahram's price looks lower, but Saeed costs 52,800 EGP less.

## 3. Score, from 0 to 100

| Part | Weight | Calculation |
|---|---|---|
| Cost | 60% | `100 x cheapest cost / this cost` |
| Reliability | 25% | `100 x (on-time deliveries + 1) / (deliveries + 2)` |
| Delivery date | 15% | 100 if on time, minus 10 for each day after the needed-by date |

For the example, with the demo delivery history:

| | Cost | Reliability | Delivery date | Score |
|---|---|---|---|---|
| Saeed | 100 | 80 (7 of 8 on time) | 100 | **95.0** |
| Ahram | 97 | 37.5 (2 of 6 on time) | 80 (2 days late) | **79.6** |

**Why +1 and +2 in reliability?** A new supplier starts at 50, neither trusted nor punished. One late delivery gives 33, not 0. The more history there is, the less this adjustment matters. An overdue order with no delivery counts as late.

Ties go to the lower cost, then the earlier delivery date.

## Usual price: a warning, not a score

Each price is also compared with what this contractor was quoted lately for the same material:

- Unit price before VAT and without delivery, in the material's own unit, EGP only.
- The last price of each supplier in each **other** purchase of the last 30 days. The quotes being judged never set their own standard.
- The usual price is the median, so one absurd quote does not move it. With fewer than 3 quotes there is no usual price.
- More than 10% above or below is "far". Too cheap counts too: it may be a mistake or a wrong unit.

A far price is marked for the officer and the manager. The agent does not draft it and leaves it to a person. People may still go on.

## Expiry

Each quote shows how long it is still valid. In the last quarter of that time, and at most a day before the end, the system asks that supplier again, once. The old price stays valid until it ends or the supplier answers. Nobody is asked if the quote was incomplete, refused or bought, if the supplier already wrote again, or if the needed-by date has passed.

## Known limits

- The 10% and the 30 days were chosen by judgement. If the whole market jumps, many good quotes are marked until the median catches up.

- Reliability has a strong effect. A supplier with 10 of 10 on time scores 91.7, against 50 for a new one. That gap is worth 10.4 points, enough to beat a price about 17% lower. The weights were chosen by judgement and should be tested with real buyers.
- Reliability looks at dates only, not at quality or missing quantities. Old and recent deliveries count the same.
- Payment terms are shown to the manager but not scored.
