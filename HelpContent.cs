// Punctual - offers punctuation, capitals and (if you like) spelling for what you typed. You decide.
// Copyright (C) 2026 Sara Drew (jadekitten)
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without
// even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License (LICENSE file) for more details, or <https://www.gnu.org/licenses/>.

namespace Punctual
{
    /// <summary>Punctual's help: shown in the Help window, and written out as docs/HELP.md.</summary>
    public static class HelpContent
    {
        public const string App = "Punctual";
        public const string GuideUrl = "https://github.com/jadekitten/Punctual/blob/main/docs/HELP.md";
        public const string Intro = "Punctual offers to add punctuation, capitals and, if you like, spelling to what you typed. Shift, commas and apostrophes all cost extra effort, and for many disabled people that effort is better spent elsewhere. Type however is easiest, and let Punctual offer the rest.";

        public static readonly HelpTopic[] Topics =
        {
            new HelpTopic("start", "Getting started",
                "1. Type in any app, as plainly as you like: i cant make it on monday can we do wednesday instead",
                "2. Leave the cursor in the text and press Ctrl+Alt+P. (You can choose another shortcut, even a single key such as F8, or a button to click.)",
                "3. A small window shows the tidied version: I can't make it on Monday. Can we do Wednesday instead?",
                "4. Press Enter to use it, or Esc to keep what you typed.",
                "Nothing changes until you say so. If you change your mind afterwards, click Undo and your own words come back.",
                "You can practise in the Try it here box in Punctual's window first."),
            new HelpTopic("offer", "The offer window",
                "The box at the top is the suggestion. Everything Punctual changed is underlined; spellings have a wavy line. What you typed is shown below it.",
                "• Use this (Enter): puts the suggestion in place of what you typed.",
                "• Keep mine (Esc): closes the window. Your text stays exactly as it was.",
                "• Edit first (Alt+E): change the suggestion yourself, then press Enter to use it. Shift+Enter starts a new line.",
                "• Copy (Alt+C): copies the suggestion, to paste wherever you like.",
                "• Suggest spellings too (Alt+S): switches spelling on or off. Punctual remembers it.",
                "• Put my words back (Alt+U): shown when you ask again in text Punctual has just tidied. It brings back what you typed.",
                "When a short word could be several others (pwws: paws? pews?), or looks like a slip for a much commoner word (dine: done?), Punctual leaves it as you typed it and shows buttons to choose from. Click the one you meant, or ignore them. It asks in the same way about a missing space that could be two things (toher: to her, or other?), a comma that may have been an M (,pre: more?), and an unusual word that may be a name.",
                "If Punctual can't work in an app, the same window says why, and what you can do instead."),
            new HelpTopic("undo", "Undo",
                "After you use a suggestion, a small bar at the bottom of the screen says Done, with an Undo button. It stays for 10 seconds unless you choose longer. It doesn't take the keyboard, so you can carry on typing.",
                "Missed it? Put the cursor back in the text and press the shortcut again: the window then has a Put my words back button.",
                "In most apps, Ctrl+Z works as well.",
                "Punctual only remembers the last change, and forgets it when it closes. If you've changed the text since, Punctual leaves it alone and offers to copy your original words instead."),
            new HelpTopic("try", "Try it here",
                "Type or paste anything into the box and click Tidy this (or press Ctrl+Enter). You get the same window as in other apps.",
                "It's also the way round for apps Punctual can't reach: paste the text here, tidy it, then click Copy it all and paste it back."),
            new HelpTopic("suggest", "What Punctual suggests",
                "Punctual adds full stops, commas, question marks, capitals and missing apostrophes. It keeps the marks you typed (with spelling on, there are two exceptions: a stray \\ at the very end, beside Enter, and it's own for its own), and it doesn't rewrite, reword or change your tone. Slang stays: gonna is still gonna, and lol is still lol.",
                "Before it shows you anything, Punctual compares its suggestion with what you typed. If a word was added, lost or changed, other than a spelling it's showing you, it throws the suggestion away.",
                "Q: Suggest spellings too",
                "Off until you turn it on. It uses the spell checker built into Windows, and only suggests a word that's very close to what you typed. British and American spellings are both left as they are. It knows which keys are next to each other, so it expects slips like daughrer for daughter (on a QWERTY keyboard), and it puts back a missing space next to a little word, as in inthe. It leaves common initials such as NHS and ADHD alone, and less common names it knows. It can't usually spot a wrong word that's spelled right, such as their for there, or in for on.",
                "Q: When I type u, I mean I",
                "U is next to I on the keyboard. If you never type u for you, switch this on, and u, u'll and u've are suggested as I, I'll and I've. It works with spelling on or off. It's off to begin with.",
                "Q: Finish the last sentence with a full stop",
                "Some people find a full stop at the end of a chat message cold. Switch this off to leave the last one out. Question marks are still suggested.",
                "Q: With nothing selected, take",
                "If you select some text first, Punctual always uses that. With nothing selected, it takes the paragraph the cursor is in, or everything in the box if you choose that.",
                "Q: Text size, and how long Undo stays",
                "Make the offer bigger if small text is hard to read, and give Undo as long as you need."),
            new HelpTopic("words", "My words",
                "Words to always write exactly this way: names (Aoife), brands, slang, short forms you like. Put one on each line, with the capitals you want.",
                "Punctual then gives them those capitals, never suggests another spelling for them, and with spelling switched on, corrects small slips in them (Mariposs becomes Mariposa). That includes names with capitals inside, such as YouTube. Windows doesn't know every name, so if spelling is on, add the less common names you use."),
            new HelpTopic("startup", "Shortcut, button and start-up",
                "Q: Shortcut",
                "Click it, then press the keys you want, for example F8 or Ctrl+Alt+P. Esc cancels. If another program already uses the keys, Punctual says so.",
                "Q: The button that stays on top",
                "If pointing is easier than pressing keys, switch this on. Click the button while you're typing in any app, and the offer appears. Drag it wherever suits you.",
                "Q: Start with Windows",
                "Punctual starts quietly in the tray by the clock when you sign in, so the shortcut works straight away.",
                "Q: The close button keeps Punctual running in the tray",
                "Closing the window then hides it, and the shortcut still works. Click the icon by the clock to open the window again, or right-click it and choose Quit Punctual."),
            new HelpTopic("limits", "What Punctual gets wrong",
                "Punctual makes mistakes, so read the offer before you use it. In our own tests, short sentences came out right about 9 times in 10, and longer messages with several sentences and no punctuation about 7 times in 10. Those were sentences written for testing, so yours may do better or worse.",
                "• It can miss where one sentence ends and the next begins, or split one in the wrong place.",
                "• It can miss commas in lists, above all lists of names (tom lucy and ahmed).",
                "• It can miss capitals on unusual names, or give one to a word that's also a name, such as turkey or march. My words helps with names.",
                "• With spelling on, it can pick the wrong word for a slip, or respell a name it doesn't know. Look for the wavy line.",
                "• Its, were, well, ill and id are only given an apostrophe when the words around them make it clear.",
                "• It only adds full stops, commas, question marks and apostrophes: no exclamation marks, quotation marks, colons or dashes.",
                "• It works in English only."),
            new HelpTopic("apps", "Which apps it works in",
                "Punctual is made to work in ordinary text boxes: browsers, email, chat, Word, Notepad and most others. It hasn't been tried in every app, so please tell us where it doesn't work.",
                "• Text goes back as plain text. Bold, links, colours and pictures inside the text you tidy are lost, so select just the plain part. If Punctual sees a picture or table in the way, it stops.",
                "• In apps that don't share their text with Windows, select your words first, then ask.",
                "• It stays out of command windows, and Windows doesn't let it work in programs run as administrator.",
                "• It needs Ctrl+C and Ctrl+V to mean copy and paste in that app."),
            new HelpTopic("how", "How Punctual works",
                "Punctual has two parts: a small language model (7 MB, inside the app) that says where marks and capitals probably go, and plain rules that decide what to do with that. The model can only point at places between and in your words. It has no way to write words of its own.",
                "It reads your text through Windows' accessibility interface, the one screen readers use, or with Ctrl+C if the app doesn't offer that. It puts the new text in with Ctrl+V.",
                "Your clipboard is put back afterwards. A few special kinds of clipboard content, such as things copied inside some design programs, may not survive that. Punctual asks Windows to keep its own text out of clipboard history (Win+V), but when an app needs Ctrl+C, that copy is made by the app and may show up there."),
            new HelpTopic("trouble", "Troubleshooting",
                "Q: Nothing happens when I press the shortcut.",
                "Open Punctual's window and look next to the shortcut: another program may already use it. Choose a different one.",
                "Q: It says to select my words first.",
                "That app doesn't share its text with Windows. Select the words, then ask again.",
                "Q: It says the text changed while Punctual was open.",
                "Something else changed the text, so Punctual left it alone rather than risk overwriting it. Ask again.",
                "Q: It takes more or less text than I want.",
                "Select exactly the words you want first, or change With nothing selected, take.",
                "Q: It keeps getting a name wrong.",
                "Add it to My words."),
            new HelpTopic("support", "Getting help, and privacy",
                "Punctual never goes online. It has no account and no telemetry, and it doesn't record what you type.",
                "It doesn't watch your typing: it only hears its own shortcut, and only looks at text when you ask. It doesn't look at boxes that Windows marks as password boxes. If a website shows your password as plain text (a Show password button), Windows may no longer mark it, so don't ask Punctual there.",
                "Your text is kept in memory while the offer is open. The last change is kept in memory so you can undo it, until the next one or until Punctual closes. Only your settings and My words are saved, in %AppData%\\Punctual\\settings.json.",
                "Punctual includes two things made by other people: the Edge-Punct-Casing language model, by Jian You and Xiangfeng Li (Apache License 2.0), and ONNX Runtime, by Microsoft (MIT License), which runs it. ONNX Runtime can report how it's used through Windows, and Punctual switches that off. The Licence button shows every licence and notice in full.",
                "Questions, problems or ideas? Email support@able-ware.com. Say which app you were typing in, and what happened. Please make up an example rather than sending a private message.",
                "Punctual is free and open source under the GNU GPL, version 3 or later, and comes with no warranty. If it helps you, you can say thanks on Ko-fi, but you never have to."),
        };
    }
}
