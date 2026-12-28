# Punctual

**Type however is easiest. Press a shortcut, and Punctual puts in the punctuation and capitals.**

Holding Shift, finding the apostrophe, going back for a capital: each one is a small extra effort, and when you're disabled those add up. Punctual lets you skip them. Type plainly in any app, press a shortcut, and Punctual puts in the punctuation, capitals and missing apostrophes, right where you typed. Press the shortcut again to get your own words back. If you'd rather look before anything changes, it can show you first. Spelling is there too, if you switch it on.

> i cant make it on monday can we do wednesday instead
>
> **I can't make it on Monday. Can we do Wednesday instead?**

It's free, with no account, no adverts and no telemetry. It works entirely on your PC and never goes online.

## What it does, and doesn't do

- **It only acts when you ask**, unless you switch on **Tidy as I type**. Press the shortcut, and it changes that text and nothing else. Undo brings back exactly what you typed.
- **You choose how.** It can change your text straight away, or show you a window first and wait for your yes.
- **Your words stay yours.** It adds full stops, commas, question marks, apostrophes and capitals. It doesn't reword, shorten or change your tone, and *gonna* stays *gonna*. Before changing anything it checks that every word is still there.
- **Spelling is optional**, and off until you turn it on. British and American spellings are both left alone. It expects slips onto the next key on a QWERTY keyboard, including the marks and figures around the letters (*rep;ace*, *don;t*, *,y*), and when a short word could be several others, or is a likely slip for a much commoner one, it asks you. If you never type *u* for *you*, a switch turns *u* into *I*, the key next to it.
- **For keys that stick**, another switch shortens long runs of a letter (*arooooound*). It's off to begin with, because some people stretch words on purpose.
- **It doesn't record your typing.** It has no keyboard hook, so it never sees which keys you press, apart from its own shortcuts. (While Tidy as I type is on, it does ask Windows whether any key was just pressed, to stay out of the way of your typing.) It looks at your text only when you ask, or while Tidy as I type is on. It doesn't look at password boxes.

## Using it

1. [Download Punctual.exe](https://github.com/jadekitten/Punctual/releases/latest/download/Punctual.exe) and run it. There's nothing to install, but it needs the free [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64). Windows offers to get it if it's missing.
2. While typing in another app, press **Ctrl+Alt+X**.
3. Your text is tidied where it is. **Press the shortcut again** to get your own words back, or click **Undo**, which is there for 10 seconds, or longer if you like.

To look before anything changes, set **When I press it** to **Show me first**. A window then shows the tidied text: **Enter** uses it, and **Esc** keeps yours.

![The window you get with Show me first: the tidied text with every change underlined, and buttons to use it or keep yours](docs/punctual-offer.png)

### Tidy as I type

Switch this on, and there's nothing to press. Punctual tidies each word after you press space, and adds the full stop or question mark when you pause. If you carry on, it changes its mind to fit. It only touches words you typed while it was on, and the paragraph you're in when you switch it on (you can turn that part off). It keeps anything you've corrected by hand just as you left it, and stays out of any app you list. Press the shortcut to get your own words back. It's off to begin with, and works in apps that share their text with Windows.

### Learn my typing

Everyone's slips are different, so you can teach Punctual yours. Type how a word came out and what you meant (*rge*, *the*), or copy a few everyday sentences the way you normally type. It learns those words, and habits such as landing on R instead of T, which helps with words you never taught it. It's off to begin with, needs spelling switched on, and learns only from what you put in there, never from your other typing. It keeps pairs of words, not sentences, on your PC, in a list you can change or clear.

![Learn my typing: boxes for how a word came out and what you meant, a sentence to copy, and the list of what it has learned](docs/punctual-learn.png)

### On Christmas Day

On 25 December, Punctual's icon wears a Santa hat and snow falls in its window. It all goes by itself at midnight. A button stops the snow, and there's none if animations are switched off in Windows.

### On and off

One switch turns all of Punctual on or off: at the top of its window, from its icon by the clock, or with **Ctrl+Alt+J** in any app. While it's off, it doesn't look at or change anything in your other apps, and the icon turns grey. Your settings stay as they are.

If the shortcut is awkward, choose another (a single key such as F8 works), or switch on a small button that stays on top, so you can click instead. The offer's text can be made bigger. Add names and slang to **My words**, and Punctual will always write them your way. If you share your screen or PC, you can hide that list behind a password.

The full guide is in [docs/HELP.md](docs/HELP.md), and in the app: press F1 anywhere.

## How accurate is it?

Measured on sentences written for testing, and counting one misplaced comma as a miss:

- **Short sentences: 91 of 98** exactly right (93%).
- **Longer messages with no punctuation at all: 22 of 30** (73%).
- **900 made-up slips in everyday words, with spelling on: 660 put right** (73%), 147 left as typed, 20 asked about and 73 (8%) changed to the wrong word. So do read it over.
- **Slips onto the next key, with spelling on (*daughrer*): 24 of 30** (80%), or 27 after clicking a word it offered.
- **Learn my typing: a small but real gain.** We made up eight typists with habits of their own, and tested words they had never taught it. 80% were put right with no teaching, 84% after 10 examples and 90% after 40. People are messier than that, so yours may differ.
- **Text that was already right: 24 of 24** left alone.
- **Words changed, added or lost: none.**

So do read the result before you send it. The mistakes it makes most:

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
- It's new. So far it has had a few days of real use on one Windows 10 PC, plus our own tests in Firefox and Edge. If it doesn't work somewhere, please say so.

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
