# How accurate is Punctual?

Every sentence here was written for this project by Claude, the AI that helped build Punctual. None are real messages. They're in `tests/accuracy`, and this file is made by the tests, so anyone can check it:

```
dotnet run -c Release --project tests\Punctual.Tests -- --report
```

## The short version

| Set | Exactly right, first time it was run | Exactly right now |
|---|---|---|
| Short sentences Punctual hadn't been built around | 91 of 98 (93%) | 92 of 98 |
| Longer messages (mostly two or three sentences, no punctuation at all) | 22 of 30 (73%) | 22 of 30 |
| Spelling, switched on | 15 of 15 | 15 of 15 |
| Slips onto the next key, spelling on: sentences written by Claude | 5 of 15 | 11 of 15 |
| Slips onto the next key, spelling on: slips made at random by a program | 20 of 25 | 19 of 25 |
| Slips onto the next key, spelling on: 30 more made by the program | 24 of 30, or 27 after clicking a word it offered | 24 of 30, or 27 |
| Text that was already right, left exactly as it was | 24 of 24 | 24 of 24 |
| Sentences where a word was added, lost or changed (spelling off) | 0 | 0 |

"Exactly right" is strict: one comma out of place counts as a miss. Where English allows a choice (a comma or not before "and"), each acceptable version was listed before the test was run.

## How to read these numbers

- **The first column is the fair one.** Those sentences were held back until the rules were finished. After the first run, two kinds of mistake were bad enough to fix ("I finished the book. You lent me…" and a last word cut off, like "Take it easy. Today."), so the second column is no longer a test on unseen text.
- **Slips onto the next key** (*daughrer* for *daughter*) were added after a tester pointed them out. The first version got 5 of 15, mostly by choosing rare words over common ones. That was fixed, and the second set was made to check it on slips it hadn't seen. Many of the misses that are left are slips that make another real word (*shoo* for *shop*), which a spell checker can't see.
- **Asking.** When a short word could be several others, or is a rare word one key from a very common one (*dine*, *done*), Punctual leaves it and offers the choices as buttons. In 128 messages with no slips in them it didn't ask once. (It asked twice before a list of everyday short words was added.)
- **They're small sets, and one writer wrote them.** Your own writing will differ. Unusual names, very long messages without any punctuation, dialect and technical words will do worse.
- **There's no independent test yet**, and Punctual has only had a few days of real use, on one PC.
- The spell checker is the one in Windows, tested on a PC with US English. Other PCs may have other English dictionaries.

## Why this model

Two free models that run on your own PC were compared on the same sentences, with the same simple clean-up, before Punctual's own rules:

| | Size | Short sentences used while building (78 of them) | Longer messages (15 and 30) |
|---|---|---|---|
| Edge-Punct-Casing (used in Punctual) | 7 MB | 62 right | 12 and 21 right |
| 1-800-BAD-CODE English | 210 MB | 63 right | 11 and 22 right |

They did equally well, so Punctual uses the small one. (On its own, Edge-Punct-Casing often leaves off the last mark, so it was made to choose between "." and "?" there. Without that it got 8 of 78.) Online services were ruled out: your messages stay on your PC.
