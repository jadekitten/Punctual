# Punctual

**Type however is easiest. Punctual offers the punctuation and capitals, and you decide.**

![The offer window: the tidied text with every change underlined, and buttons to use it or keep yours](docs/punctual-offer.png)

Holding Shift, finding the apostrophe, going back for a capital: each one is a small extra effort, and when you're disabled those add up. Punctual lets you skip them. Type plainly in any app, press a shortcut, and Punctual shows you a version with the punctuation, capitals and missing apostrophes put in. Press Enter to use it, or Esc to keep yours. Spelling is there too, if you switch it on.

> i cant make it on monday can we do wednesday instead
>
> **I can't make it on Monday. Can we do Wednesday instead?**

It's free, with no account, no adverts and no telemetry. It works entirely on your PC and never goes online.

## What it does, and doesn't do

- **It offers. It never changes anything by itself.** Undo brings back exactly what you typed.
- **Your words stay yours.** It adds full stops, commas, question marks, apostrophes and capitals. It doesn't reword, shorten or change your tone, and *gonna* stays *gonna*. Before showing you a suggestion it checks that every word is still there.
- **Spelling is optional**, and off until you turn it on. British and American spellings are both left alone. It expects slips onto the next key on a QWERTY keyboard, and when a short word could be several others, or is a likely slip for a much commoner one, it asks you. If you never type *u* for *you*, a switch turns *u* into *I*, the key next to it.
- **It doesn't watch you type.** It only hears its own shortcut, and only looks at text when you ask. It doesn't look at password boxes.

## Using it

1. [Download Punctual.exe](https://github.com/jadekitten/Punctual/releases/latest/download/Punctual.exe) and run it. There's nothing to install, but it needs the free [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64). Windows offers to get it if it's missing.
2. While typing in another app, press **Ctrl+Alt+P**.
3. **Enter** uses the suggestion. **Esc** keeps yours. **Undo** is there for 10 seconds afterwards, or longer if you like.

If that shortcut is awkward, choose another (a single key such as F8 works), or switch on a small button that stays on top, so you can click instead. The offer's text can be made bigger. Add names and slang to **My words**, and Punctual will always write them your way.

The full guide is in [docs/HELP.md](docs/HELP.md), and in the app: press F1 anywhere.

## How accurate is it?

Measured on sentences written for testing, and counting one misplaced comma as a miss:

- **Short sentences: 91 of 98** exactly right (93%).
- **Longer messages with no punctuation at all: 22 of 30** (73%).
- **Slips onto the next key, with spelling on (*daughrer*): 24 of 30** (80%), or 27 after clicking a word it offered.
- **Text that was already right: 24 of 24** left alone.
- **Words changed, added or lost: none.**

So do read the offer before you use it. The mistakes it makes most:

- missing where one sentence ends and the next begins, or splitting in the wrong place
- missing commas in lists, above all lists of names (*tom lucy and ahmed*)
- capitals on words that are also names (*turkey*, *march*)

[docs/accuracy.md](docs/accuracy.md) has the full results, every single mistake, and why you should take these numbers with some care: the sets are small, and they were written by the same AI that helped build the app.

## Other limits

- English only.
- Text goes back as plain text, so bold, links and other formatting inside the part you tidy are lost. If there's a picture or table in the way, Punctual stops.
- Some apps don't share their text with Windows. There, select your words first. Command windows and programs run as administrator are left out.
- It uses the clipboard to put text back, and restores what was on it. A few special kinds of clipboard content may not survive.
- It adds no exclamation marks, quotation marks, colons or dashes.
- It's new, and hasn't been tried in many apps yet. If it doesn't work somewhere, please say so.

## Help and contact

Email support@able-ware.com. Please make up an example rather than sending a private message.

## Building it

You need the .NET 8 SDK on Windows.

```
dotnet publish Punctual.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
dotnet run -c Release --project tests\Punctual.Tests
```

The tests send no key presses, leave the clipboard alone, and run on a separate hidden desktop, so they can't get in the way of what you're doing.

## Licence

Punctual is free software under the [GNU GPL, version 3 or later](LICENSE), © 2026 Sara Drew. It includes the Edge-Punct-Casing model (Apache-2.0) and ONNX Runtime (MIT): see [THIRD-PARTY.md](THIRD-PARTY.md) and [ONNX-RUNTIME-NOTICES.txt](ONNX-RUNTIME-NOTICES.txt). ONNX Runtime reports usage through Windows by default, and Punctual switches that off. It comes with no warranty.

Punctual is an [Able-Ware](https://able-ware.com) app: free accessibility software. It was made with help from Claude, an AI by Anthropic.
