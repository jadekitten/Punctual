# Punctual: plan

**What it does.** You type quickly in any app and press a hotkey. Punctual shows a tidied version in a small popup next to it. Enter takes it, Esc ignores it, and the hotkey again (or Undo) puts your own words back. Nothing changes until you say yes.

## 1. How the text is tidied

| Option | Private? | Size | Verdict |
|---|---|---|---|
| Online service (LLM or grammar API) | No: messages leave the PC | 0 | **Rejected.** Breaks the Able-Ware promise |
| Rules only | Yes | 0 | Reliable for "i", contractions, days and months, questions. Can't find where run-on sentences split. Kept, as the safety layer |
| Edge-Punct-Casing (small neural model) | Yes | 7 MB | Apache-2.0. Candidate A |
| 1-800-BAD-CODE English model | Yes | about 53 MB compressed, 210 MB original | Apache-2.0. Candidate B |
| Larger multilingual models | Yes | 270 MB to 2 GB | Too big |
| Windows spell checker (spelling only) | Yes, built in | 0 | **Chosen** for spelling. Uses the languages and words already in Windows |
| Hunspell plus a dictionary | Yes | about 1 MB | Not needed while Windows' own works |

Chosen design: **model suggests, rules decide.** The model only says "a comma here" or "a capital there". Code applies those marks to the person's own words, so the model has no way to add, drop or reword anything. A final check compares the words before and after and refuses the suggestion if any word changed (other than an allowed contraction or spelling fix). Whichever candidate does better on the test sentences is the one that ships. Both work with GPL-3.0.

## 2. How it works in other apps

1. The hotkey (default Ctrl+Alt+P) looks at the focused text box through Windows' accessibility interface. If it's a password box, Punctual stops.
2. It takes the selection if there is one, otherwise the current paragraph or message.
3. If the app doesn't offer its text that way, Punctual copies the selection, and puts the clipboard back afterwards.
4. The popup shows the suggestion with the changes marked, and has large buttons and keys.
5. Accept replaces only that text. Undo puts back exactly what was there.

Punctual doesn't watch typing: it has no keyboard hook, keeps no history, and only reads text when asked.

## 3. How accuracy is measured

At least 150 sentences written for this project, typed plainly and paired with the expected result: statements, questions, names, "i", contractions, lists, slang, run-ons, numbers and links, plus text that is already correct and must come back unchanged. They're split into a set used while building and a set held back until the end. Reported: exact matches, marks and capitals right or missed or wrong, already-correct text damaged, words changed (must be 0), and every mistake listed.
