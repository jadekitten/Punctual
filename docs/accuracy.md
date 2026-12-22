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
- **There's no independent test yet**, and nobody has tried Punctual in daily use yet.
- The spell checker is the one in Windows, tested on a PC with US English. Other PCs may have other English dictionaries.

## Why this model

Two free models that run on your own PC were compared on the same sentences, with the same simple clean-up, before Punctual's own rules:

| | Size | Short sentences used while building (78 of them) | Longer messages (15 and 30) |
|---|---|---|---|
| Edge-Punct-Casing (used in Punctual) | 7 MB | 62 right | 12 and 21 right |
| 1-800-BAD-CODE English | 210 MB | 63 right | 11 and 22 right |

They did equally well, so Punctual uses the small one. (On its own, Edge-Punct-Casing often leaves off the last mark, so it was made to choose between "." and "?" there. Without that it got 8 of 78.) Online services were ruled out: your messages stay on your PC.

## Longer messages, final set

**22 of 30** came out exactly as an accepted answer (73%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 75 | 4 | 5 |
| Capitals added | 66 | 4 | 1 |

Sentences where a word was changed, added or lost: **0**.

| Kind of sentence | Exactly right |
|---|---|
| message | 15 of 22 |
| relative | 7 of 8 |

Every one it got wrong:

- Typed: `i loved the film you picked and i want to see it again`<br>Punctual: `I loved the film. You picked, and I want to see it again.`<br>Wanted: `I loved the film you picked, and I want to see it again.`
- Typed: `mum said dinner is at seven dont forget to bring your brother`<br>Punctual: `Mum said dinner is at seven, don't forget to bring your brother.`<br>Wanted: `Mum said dinner is at seven. Don't forget to bring your brother.`
- Typed: `we got the keys today i cant believe its finally ours you have to come and visit`<br>Punctual: `We got the keys today. I can't believe its finally, ours. You have to come and visit.`<br>Wanted: `We got the keys today. I can't believe it's finally ours. You have to come and visit.`
- Typed: `i didnt sleep much last night my back was hurting so i will take it easy today`<br>Punctual: `I didn't sleep much last night, my back was hurting, so I will take it easy today.`<br>Wanted: `I didn't sleep much last night. My back was hurting, so I will take it easy today.`
- Typed: `i think we should cancel the weather looks awful and nobody can drive`<br>Punctual: `I think we should cancel the weather looks awful, and nobody can drive.`<br>Wanted: `I think we should cancel. The weather looks awful, and nobody can drive.`
- Typed: `thanks for asking im doing ok some days are harder than others how are you`<br>Punctual: `Thanks for asking I'm doing ok. Some days are harder than others. How are you?`<br>Wanted: `Thanks for asking. I'm doing ok. Some days are harder than others. How are you?`
- Typed: `please can you leave the parcel by the back door i cant get to the front quickly`<br>Punctual: `Please, can you leave the parcel by the back door. I can't get to the front quickly.`<br>Wanted: `Please can you leave the parcel by the back door? I can't get to the front quickly.`
- Typed: `the plants need water twice a week and the cat eats at six call me if anything goes wrong`<br>Punctual: `The plants need water twice a week, and the cat eats at six call me if anything goes wrong.`<br>Wanted: `The plants need water twice a week, and the cat eats at six. Call me if anything goes wrong.`

## Short sentences, held back at first

**92 of 98** came out exactly as an accepted answer (94%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 123 | 4 | 1 |
| Capitals added | 133 | 1 | 0 |

Sentences where a word was changed, added or lost: **0**.

| Kind of sentence | Exactly right |
|---|---|
| contraction | 15 of 15 |
| correct | 12 of 12 |
| i | 3 of 3 |
| list | 4 of 5 |
| names | 10 of 11 |
| notquestion | 6 of 6 |
| numbers | 5 of 5 |
| partial | 6 of 6 |
| question | 11 of 11 |
| runon | 6 of 7 |
| slang | 4 of 7 |
| statement | 10 of 10 |

Every one it got wrong:

- Typed: `they march every march`<br>Punctual: `They march every march.`<br>Wanted: `They march every March.`
- Typed: `she is kind funny and very clever`<br>Punctual: `She is kind funny and very clever.`<br>Wanted: `She is kind, funny and very clever.`
- Typed: `haha yeah i saw that`<br>Punctual: `Haha, yeah. I saw that.`<br>Wanted: `Haha, yeah, I saw that.`
- Typed: `gotta go talk soon`<br>Punctual: `Gotta go talk soon.`<br>Wanted: `Gotta go, talk soon.`
- Typed: `dunno maybe later`<br>Punctual: `Dunno maybe later.`<br>Wanted: `Dunno, maybe later.`
- Typed: `sorry for the short reply typing is hard today are you ok`<br>Punctual: `Sorry for the short reply typing is hard today. Are you ok?`<br>Wanted: `Sorry for the short reply. Typing is hard today. Are you ok?`

## Spelling, held back

**15 of 15** came out exactly as an accepted answer (100%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 9 | 0 | 0 |
| Capitals added | 13 | 0 | 0 |

Punctual asked about 0 words, and in **0** more sentences clicking a word it offered gives the right answer.

| Kind of sentence | Exactly right |
|---|---|
| keep | 5 of 5 |
| spelling | 10 of 10 |

Every one it got wrong:

- none

## Short sentences used while building

**94 of 98** came out exactly as an accepted answer (96%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 131 | 1 | 2 |
| Capitals added | 146 | 0 | 1 |

Sentences where a word was changed, added or lost: **0**.

| Kind of sentence | Exactly right |
|---|---|
| contraction | 15 of 15 |
| correct | 12 of 12 |
| i | 3 of 3 |
| list | 4 of 5 |
| names | 10 of 11 |
| notquestion | 6 of 6 |
| numbers | 5 of 5 |
| partial | 6 of 6 |
| question | 10 of 11 |
| runon | 6 of 7 |
| slang | 7 of 7 |
| statement | 10 of 10 |

Every one it got wrong:

- Typed: `you got home ok right`<br>Punctual: `You got home, ok, right?`<br>Wanted: `You got home ok, right?`
- Typed: `we had turkey for christmas`<br>Punctual: `We had Turkey for Christmas.`<br>Wanted: `We had turkey for Christmas.`
- Typed: `we invited tom lucy and ahmed`<br>Punctual: `We invited Tom Lucy and Ahmed.`<br>Wanted: `We invited Tom, Lucy and Ahmed.`
- Typed: `the food was great the service was slow we will go back though`<br>Punctual: `The food was great, the service was slow. We will go back, though.`<br>Wanted: `The food was great. The service was slow. We will go back though.`

## Longer messages used while building

**15 of 15** came out exactly as an accepted answer (100%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 38 | 0 | 0 |
| Capitals added | 37 | 0 | 0 |

Sentences where a word was changed, added or lost: **0**.

| Kind of sentence | Exactly right |
|---|---|
| message | 7 of 7 |
| relative | 8 of 8 |

Every one it got wrong:

- none

## Spelling used while building

**14 of 15** came out exactly as an accepted answer (93%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 12 | 0 | 0 |
| Capitals added | 14 | 1 | 0 |

Punctual asked about 0 words, and in **0** more sentences clicking a word it offered gives the right answer.

| Kind of sentence | Exactly right |
|---|---|
| keep | 4 of 5 |
| spelling | 10 of 10 |

Every one it got wrong:

- Typed: `im gonna watch bluey with nana`<br>Punctual: `I'm gonna watch bluey with Nana.`<br>Wanted: `I'm gonna watch Bluey with Nana.`

## Slips onto neighbouring keys, first set

**11 of 15** came out exactly as an accepted answer (73%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 16 | 0 | 0 |
| Capitals added | 16 | 0 | 0 |

Punctual asked about 1 words, and in **1** more sentences clicking a word it offered gives the right answer.

| Kind of sentence | Exactly right |
|---|---|
| slip | 11 of 15 |

Every one it got wrong:

- Typed: `the docyor said it was fime`<br>Punctual: `The doctor said it was time.`<br>Wanted: `The doctor said it was fine.`
- Typed: `did you fees the cat this mprning`<br>Punctual: `Did you fees the cat this morning?`<br>Wanted: `Did you feed the cat this morning?`
- Typed: `the televosion is too loid`<br>Punctual: `The television is too loid.`<br>Wanted: `The television is too loud.`
- Typed: `what tine is the appointmemt`<br>Punctual: `What tine is the appointment?`<br>Wanted: `What time is the appointment?`

## Slips made by a program

**19 of 25** came out exactly as an accepted answer (76%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 24 | 0 | 1 |
| Capitals added | 25 | 0 | 1 |

Punctual asked about 2 words, and in **2** more sentences clicking a word it offered gives the right answer.

| Kind of sentence | Exactly right |
|---|---|
| slip | 19 of 25 |

Every one it got wrong:

- Typed: `we had cinner in the garden`<br>Punctual: `We had canner in the garden.`<br>Wanted: `We had dinner in the garden.`
- Typed: `what timw does the shoo open`<br>Punctual: `What time does the shoo open?`<br>Wanted: `What time does the shop open?`
- Typed: `the pillow keeps slkpping down`<br>Punctual: `The pillow keeps slopping down.`<br>Wanted: `The pillow keeps slipping down.`
- Typed: `vould you move the lamp a kittle`<br>Punctual: `Could you move the lamp a kittle?`<br>Wanted: `Could you move the lamp a little?`
- Typed: `we need mors bread and cheese`<br>Punctual: `We need Mors, bread and cheese.`<br>Wanted: `We need more bread and cheese.`
- Typed: `the woup neede more pepper`<br>Punctual: `The soup need more pepper.`<br>Wanted: `The soup needs more pepper.`

## More slips made by a program

**24 of 30** came out exactly as an accepted answer (80%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 28 | 0 | 3 |
| Capitals added | 31 | 0 | 0 |

Punctual asked about 4 words, and in **3** more sentences clicking a word it offered gives the right answer.

| Kind of sentence | Exactly right |
|---|---|
| slip | 24 of 30 |

Every one it got wrong:

- Typed: `the game runs better on my ole laptop`<br>Punctual: `The game runs better on my ole laptop.`<br>Wanted: `The game runs better on my old laptop.`
- Typed: `xan we play something together tonight`<br>Punctual: `Xan, we play something together tonight.`<br>Wanted: `Can we play something together tonight?`
- Typed: `is djnner nearly ready`<br>Punctual: `Is dinner nearly ready.`<br>Wanted: `Is dinner nearly ready?`
- Typed: `her dob likes the show`<br>Punctual: `Her don likes the show.`<br>Wanted: `Her dog likes the snow.`
- Typed: `ths meeting starta at noon`<br>Punctual: `The meeting starta at noon.`<br>Wanted: `The meeting starts at noon.`
- Typed: `tye bdd needs clean sheets`<br>Punctual: `The bdd needs clean sheets.`<br>Wanted: `The bed needs clean sheets.`

## Slips onto neighbouring keys, used while building

**7 of 8** came out exactly as an accepted answer (88%).

| | Right | Missed | Wrong |
|---|---|---|---|
| Marks added | 7 | 0 | 2 |
| Capitals added | 10 | 0 | 0 |

Punctual asked about 0 words, and in **0** more sentences clicking a word it offered gives the right answer.

| Kind of sentence | Exactly right |
|---|---|
| slip | 7 of 8 |

Every one it got wrong:

- Typed: `cab you hwlp me with somethibg`<br>Punctual: `Cab, you help me with something.`<br>Wanted: `Cab you help me with something?`
