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

using System;
using System.Collections.Generic;
using System.Linq;

namespace Punctual
{
    /// <summary>The word lists behind Punctual's rules. All lower case, with straight apostrophes.</summary>
    internal static class Words
    {
        static HashSet<string> Set(string s) => new HashSet<string>(s.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

        /// <summary>Missing apostrophes with only one sensible reading. (its, lets, ill and id need their neighbours: see Tidier.)</summary>
        public static readonly Dictionary<string, string> Contractions = Set(@"
            don't can't won't isn't aren't wasn't weren't doesn't didn't hasn't haven't hadn't couldn't wouldn't shouldn't mustn't needn't ain't
            i'm i've you're you've you'll you'd they're they've they'll they'd we've he's she's that's that'll what's where's who's how's there's here's when's
            it'll it'd could've would've should've might've must've y'all o'clock").ToDictionary(w => w.Replace("'", ""), w => w);

        /// <summary>Casual words that are fine as they are: never respelled, never put in capitals.</summary>
        public static readonly HashSet<string> Casual = Set(@"
            lol lmao rofl omg idk idc brb tbh imo imho btw fyi smh rn ngl tho thru cuz coz cos bc ppl msg msgs pic pics k kk jk ttyl bff bf gf sup hiya innit cya
            ty tysm yw np wtf af ily ik iirc afaik asap u r ur urs n b y thx thnx tnx pls plz gonna wanna gotta gimme lemme kinda sorta dunno nah yeah yep yup nope
            haha hahaha hehe hmm hm mm mmm uh um umm er erm aw aww ooh oh ooo yay yo ok okay oki alright meh ugh pfft whoa ta ma da pa til abt tmrw tmr tonite wknd luv
            xo xx xxx x pjs vibes cringe yeet sus bruh bro sis fam hun hon defo deffo obvs probs soz ace gd gr8 l8r m8 w8 b4 2day 2moro ooooh soo sooo nooo yesss");

        /// <summary>First names Windows' spell checkers often don't know, so they're never respelled.</summary>
        public static readonly HashSet<string> Names = Set(@"
            aaliyah abiola adaeze adebayo aditi ahsan aisling akua amara amina ananya aneesa anjali anwen aoife arjun ashok ayaan ayesha ayodele azadeh bronagh caoimhe carys chiamaka chidi
            chinedu ciara cillian daiyu deepak deepika dilnoza eilidh eimear eluned emeka ewa eoin fatima farah fatoumata femi fionnuala folake grainne giang gwilym haruka hiroshi hyun ifeoma imani
            iorwerth isla jaspreet jiho jiwoo joaquin junaid kateryna katarzyna kavya keisha kenji khadija kofi krzysztof kwabena kwame lakshmi latisha llinos lwazi magda malgorzata mairead manpreet maryam
            meera mehmet mehwish mihai minh minjun mohammed muhammad mustafa nadia naoise natsuki neha ngozi nguyen niamh nia nikhil nkechi nnamdi oisin oksana oluwaseun olena omari orlaith padraig piotr
            pooja pranav priya rahul rajesh rania rhiannon rohan roisin ruaridh sadia saoirse sanjay sapna sakura seojun shanice shreya sian sioned siobhan sinead sunita svetlana tadhg taiwo tamika tariq
            thandiwe tomasz uzma vikram wojciech xiomara yaaba yara yasmin yejin yusuf yuki zainab zanele zofia zsofia");

        /// <summary>After these, an unknown word is probably a name, so its spelling is asked about, not changed.</summary>
        /// <summary>Contractions that are other words without their apostrophe ("its", "well"), so only a slip onto ; gives them away.</summary>
        public static readonly HashSet<string> EdgeContractions = Set("it's we're i'll we'll she'll he'll i'd we'd she'd he'd let's that's what's who's");
        /// <summary>Everyday words that are another everyday word with one letter fewer, so a stuck key could mean either.</summary>
        public static readonly HashSet<string> OneOrTwo = Set("too off loose choose meet feed hopping hoop root");
        /// <summary>With these, a stuck key in the double letter hardly ever means the word with one ("god", "se", "wek").</summary>
        public static readonly HashSet<string> PlainlyTwo = Set("good see seen been week need keep feel look book took food soon room door poor free tree three sleep really all will tell well still call small little dinner");
        /// <summary>Everyday words of other languages that aren't English ones, to tell that somebody is writing in one.</summary>
        public static readonly HashSet<string> Foreign = Set(@"
            je tu il nous vous ils elles ne que qui quoi les des une sont avec mais où mon ses cette ça c'est j'ai n'est très bien oui merci bonjour veux peux fait
            el los las una uno unos por como pero muy más esto esta este ese eso yo él ella nosotros ustedes está están soy eres que qué sí gracias hola puedo quiero tengo tiene hacer porque cuando donde
            ich sie wir ihr der und ist nicht ein eine einen für von zu wie aber auch noch kann habe hast sind wenn dann schon nein danke bitte morgen heute hause
            il gli di che non sono è hai anche questo questa bene grazie ciao molto
            uma não você eu ele ela isso muito obrigado obrigada já estou
            ik jij je hij zij wij het een niet dat dit maar ook naar bij voor geen hoe
            jag och är att det inte på som jeg ikke til av hva
            nie jest się co jak że ale czy
            bir için çok
            ako ang mga hindi");
        /// <summary>Words that belong to the one after them.</summary>
        public static readonly HashSet<string> NeverCommaAfter = Set("the a an my your our their every");
        /// <summary>"Something new, I think", "it's new, isn't it": here "new" can end a thought.</summary>
        public static readonly HashSet<string> BeforeNewAlone = Set("something anything nothing everything is are was were be it's its that's thats what's whats isn't isnt wasn't wasnt aren't arent not brand all so very pretty quite really still look looks looked feel feels like as and or old both");
        /// <summary>Everyday words that often follow a name, and that the model doesn't list.</summary>
        public static readonly HashSet<string> AfterAName = Set("tonight tomorrow yesterday today forgot brought thought caught bought taught fell drove wrote spoke rang sang broke woke threw flew instead perhaps although whenever wherever everywhere somewhere anyway afterwards sometimes straight quite could should would might");
        /// <summary>A thing comes next, not a person or a place.</summary>
        public static readonly HashSet<string> BeforeThing = Set("last next this that a an the each every per one same first second whole another few");
        public static readonly HashSet<string> BeforeName = Set("met called named name's friend friends cousin aunt auntie uncle nephew niece brother sister son daughter mr mrs ms dr miss nurse hi hello hey dear");

        /// <summary>Little words that often lose the space next to them ("inthe", "witha").</summary>
        public static readonly HashSet<string> Joins = Set("a an the to in of and my for at on with is it i was we he she so but if");

        /// <summary>Everyday short words the model doesn't list, so Punctual doesn't ask whether they're slips.</summary>
        public static readonly HashSet<string> Everyday = Set(@"
            sat ate cake hat cat mat rat bat pat fat wet pet vet jet nut cup mug jug lid pan pot tin jam ham pie egg nap hug bug rug bus van cab cot bin mop sew mow toe lip hip rib jaw chin knee shin sore ache itch numb limp
            soup lamp ramp damp bath soap towel cream cane rail bowl plate fork spoon knife sock shoe boot coat scarf glove shirt skirt dress jeans belt purse wipe wash rinse dry cook bake boil fry chew bite sip spill
            cold cool warm mild rain snow hail fog wind sunny storm mist grass tree leaf bush weed rose pond lake hill cave sand mud rock dirt dust duck goose hen cow pig goat lamb deer fox wolf bear frog toad fish
            crab moth wasp bee ant loud quiet soft rough smooth thick thin tall wide deep lazy busy calm glad sad mad cross tired sleepy bored lonely proud shy rude kind mean silly funny weird odd fake neat tidy messy
            sofa couch shelf desk chair stool door gate fence roof wall floor stair lift hoist sling brake wheel tyre tire pump hose tap sink drain bulb plug wire cable cord fuse lens tape glue rope hook nail screw bolt
            doc docs meds carer carers chair ramps pain pains tests forms clinic
            pill dose shot scan blood vein lung liver skin bone nurse ward cure heal faint dizzy sick rash cough sneeze fever flu ate eaten drank drunk slept woke awake wrote read drew drove rode flew swam sang rang
            hope wish hate love like miss kiss cry laugh yell shout scream sigh yawn blink wave clap nod wink stare peek
            afternoon allergy amazing annoyed annoying anybody appointment asleep attachment auntie awesome banana bandage bathroom battery bedroom bicycle birthday biscuit blanket boring borrow
            borrowed bought bracelet bread breakfast brilliant broke broken brother browser bucket burger butter button candle careful caregiver careless carpet carrot catheter ceiling cereal charger
            cheese chemist chicken chocolate christmas clean cleaned cleaning coffee comfortable comfy cooked cookie cookies cooking cousin cupboard curtain curtains cushion delivery dentist dinner
            dirty doctor download drawer dropped dryer elevator email emails envelope evening everybody excited exciting finished fixed folder forget forgot forgotten freezer friday fridge garbage
            garden gentle glasses gloves grandma grandpa grumpy hammer hamster happier headache headphones helped holiday hospital hugged hungry install itchy jacket jumper kettle keyboard kitchen
            kitten knocked ladder laptop laughed laundry listened lovely lunch mattress medicine mice microphone microwave monday monitor morning mouse napkin necklace neighbor neighbors neighbour
            neighbours nephew niece noisy noodles onion orange ordered oven painful pajamas parcel parcels parked parrot password pasta pharmacy physio picked pillow pills pizza plates please plugged
            potato potatoes poured printer pulled puppy pushed pyjamas quickly quietly rabbit reboot recycling remember restart rubbish sandwich saturday scanner scared scissors scratched screen
            screenshot screwdriver sending sent settings shoes shouted shower sister slippers slowly snack socks somebody someone sorry speaker speakers spilled spilt squirrel stairs stamp sticky
            stopped strawberry sugar sunday supper surgery sweater sweet tablet tablets talking teacher texted thank thanks therapy thirsty thursday tidied toaster tomato tomatoes tomorrow tonight
            towels traffic trash trousers tuesday typed typing umbrella uncle uncomfortable unplug update upload upset username vacation vacuum waiting walked walking wallet washing watched website
            wednesday weekend wheelchair wiped wondering worried worrying yesterday yoghurt yogurt");

        /// <summary>In the dictionary, but nearly always a slip. (The model lists them only as pieces of longer words.)</summary>
        public static readonly HashSet<string> Odd = Set("bur ret ole dob");

        /// <summary>The everyday two-letter words.</summary>
        public static readonly HashSet<string> Small = Set("am an as at be by do go he if in is it me my no of on or so to up us we");

        /// <summary>Always written in capitals.</summary>
        public static readonly Dictionary<string, string> Initials = "PC PCs TV TVs DVD DVDs CD CDs USB DIY GPS ROI DWP IHSS IVF PCA CNA RSPCA RNIB NHS FAQ FAQs URL URLs BBC ITV CNN NBC FBI CIA NASA USA EU CEO ADHD PTSD OCD ASD CPTSD CFS EDS IBS COPD HIV MRI ICU UTI RSI CPAP BIPAP DLA ESA SSI SSDI AAC GP RPG FPS DLC NPC NPCs GTA HDMI CPU CPUs GPU GPUs SSD PDF PDFs".Split(' ').ToDictionary(w => w.ToLowerInvariant());

        public static readonly HashSet<string> DaysAndMonths = Set("monday tuesday wednesday thursday friday saturday sunday january february april june july september october november december");

        /// <summary>A mark straight after one of these would cut a phrase in half.</summary>
        public static readonly HashSet<string> NoMarkAfter = Set(@"
            a an the my your his her its our their of to at by from with into onto and or but nor if because than as i we he she they is am are was were be been
            very really quite i'm we're they're he's she's it's i've we've i'll you'll we'll he'll she'll they'll don't can't won't didn't doesn't");

        public static readonly HashSet<string> LeadIns = Set("hi hey hello hiya so and but ok okay well yeah yes no nah lol omg oh wait sorry also anyway then now haha hmm um just wow btw morning mum mom dad");
        /// <summary>Said before a sentence gets going, and always part of it.</summary>
        public static readonly HashSet<string> Chuckles = Set("lol lmao haha hahaha hehe hmm um uh oh well ok okay yeah yep yes no nah wow anyway");
        public static readonly HashSet<string> SmallAfterLeadIn = Set("after before when while if since because but and so the this that these those it it's they they're we we're you you're he he's she she's my your there there's what how why then now");
        public static readonly HashSet<string> Subjects = Set(@"
            i you he she it we they u ya there this that these those the a an my your his her our their its anyone anybody someone somebody everyone everybody
            anything something everything any all both either mum mom dad");
        public static readonly HashSet<string> Pronouns = Set("i you he she it we they u ya there this that these those");
        public static readonly HashSet<string> Aux = Set(@"
            do does did is are am was were can could will would should shall have has had don't doesn't didn't isn't aren't wasn't weren't can't couldn't won't
            wouldn't shouldn't haven't hasn't hadn't");
        public static readonly HashSet<string> Wh = Set("who what when where why how which whose who's what's when's where's how's");
        public static readonly HashSet<string> AskStarters = Set("wanna fancy");
        public static readonly HashSet<string> Subordinators = Set("if when while after before because although though since until unless once as whenever wherever whether whatever despite in on at by during for with from");
        /// <summary>A clause starting with one of these can stand as its own sentence.</summary>
        public static readonly HashSet<string> ClauseStarts = Set("i i'm i'll i've i'd you you're you'll we we're we'll we've he he's she she's it it's they they're there there's that's this thanks sorry can could do did are how what");

        /// <summary>After "ill", these mean "I'll".</summary>
        public static readonly HashSet<string> AfterIll = Set(@"
            be have call come go get do see tell ask try send bring take make let meet pick give text ring message email check find help need want wait stay leave put
            pay buy cook eat drink sleep sort start stop finish read write watch look keep think talk speak show use just probably definitely never always also not still
            then maybe even happily gladly drop pop fix add move miss say walk drive sit stand book order post reply remember explain return join follow share sign");
        public static readonly HashSet<string> BeforeIllAdjective = Set("is was were been be feel feels feeling felt very really so too mentally seriously got get gets getting fell fall quite been terminally chronically the i'm am he's she's they're you're being look looks looked made makes");
        /// <summary>After "id", these mean "I'd".</summary>
        public static readonly HashSet<string> AfterId = Set("love like rather be have say never prefer want go appreciate probably really still also better been hate need suggest recommend just always do think get come give choose pick take");
        public static readonly HashSet<string> BeforeIdNoun = Set("my your his her their our the an a photo user student valid with no any some new national patient and or of apple");
        /// <summary>After "its", these mean "it's".</summary>
        public static readonly HashSet<string> AfterIts = Set(@"
            a an the not been so too really just all only always never like my your his their our ours yours mine because about on in at under over going gonna gone
            time ok okay fine possible impossible raining snowing working getting coming making taking looking doing being happening starting here there still almost
            nearly already also probably definitely pretty quite no worth me you him them us to what where why how when that this both either actually basically
            hard easy nice good great bad cold hot warm cool lovely late early broken dead free true wrong right important amazing awful horrible terrible funny weird strange sad safe open closed finished done ready over");
        /// <summary>…but these can also describe a thing it owns ("its hard shell"), so they need the phrase to end, or one of AfterAdjective.</summary>
        public static readonly HashSet<string> ItsAdjectives = Set("hard easy nice good great bad cold hot warm cool lovely late early broken dead free true wrong right important amazing awful horrible terrible funny weird strange sad safe open closed finished done ready over working");
        public static readonly HashSet<string> AfterAdjective = Set("to that for and but so today now out here there in i you we they he she if when today tonight again thanks enough on at with isn't");
        public static readonly HashSet<string> AfterLetsOther = Set("me him her them you people everyone anyone nobody someone");

        public static readonly HashSet<string> LoneEnd = Set(@"thanks thank thx ty sorry cheers please pls plz bye goodbye ok okay lol lmao haha though tho too right huh eh innit then honestly
            actually however love mate dude bro sis mum mom dad guys folks everyone xx x yes no yeah nah congrats congratulations hello hi unfortunately sadly");
        public static readonly HashSet<string> Determiners = Set("the a an my your his her our their this that these those some any every");
        public static readonly HashSet<string> Greetings = Set("hi hello hey dear hiya morning afternoon evening");
        public static readonly HashSet<string> SignOffs = new HashSet<string>
        {
            "thanks", "thank you", "many thanks", "thanks again", "thanks so much", "cheers", "regards", "kind regards", "best regards", "warm regards", "best wishes", "all the best",
            "love", "lots of love", "best", "sincerely", "yours sincerely", "yours faithfully", "yours truly", "take care", "talk soon", "see you soon", "xx", "xxx", "x"
        };

        /// <summary>Before "mr" at the end, and after it, these mean it's "me".</summary>
        public static readonly HashSet<string> BeforeMe = Set("tell told to for with give gave let ask asked call called help helped show showed send sent text texted email emailed message of from at about like than on by and between behind near beside after before without let's letting make made got get see saw hear heard know knew remind reminded bring brought buy bought pay paid love loves miss missed trust believe join follow meet met thank forgive excuse hurt hurts bothers bother wake woke phone phoned ring");
        public static readonly HashSet<string> AfterMe = Set("about that to a an the if when what where why how who which and or but so because for on in at with from of by tomorrow today tonight later now soon know please again too also up out off back over some any this these those your my his her their our it is was be do go have get see feel think want need as before after until first then i you he she we they him them not more something anything everything one two when's what's how's");
        public static readonly HashSet<string> Abbreviations = Set("mr mrs ms dr st prof etc vs no approx jr sr dept est tel ext inc ltd co fig pp vol");

        /// <summary>Words people often run together, with the usual spelling.</summary>
        public static readonly Dictionary<string, string> SplitWords = new Dictionary<string, string>
        { ["alot"] = "a lot", ["aswell"] = "as well", ["infact"] = "in fact", ["atleast"] = "at least", ["eachother"] = "each other", ["abit"] = "a bit", ["incase"] = "in case" };

        /// <summary>British spellings (colour, realise, centre, travelled…) are right, even when Windows only has American English.</summary>
        public static bool BritishOf(string typed, string american)
        {
            string t = typed, a = american.ToLowerInvariant();
            if (Same(t, a)) return true;
            (string, string)[] swaps =
            {
                ("our", "or"), ("ise", "ize"), ("isa", "iza"), ("isi", "izi"), ("yse", "yze"), ("ysi", "yzi"), ("tre", "ter"), ("bre", "ber"), ("ogue", "og"), ("ence", "ense"),
                ("ll", "l"), ("fulfil", "fulfill"), ("enrol", "enroll"), ("skilful", "skillful"), ("wilful", "willful"), ("instalment", "installment"), ("grey", "gray"), ("programme", "program"), ("tyre", "tire"), ("cheque", "check"), ("kerb", "curb"), ("ae", "e"), ("oe", "e"), ("mum", "mom"),
                ("jewellery", "jewelry"), ("pyjama", "pajama"), ("storey", "story"), ("plough", "plow"), ("sceptic", "skeptic"), ("mould", "mold"), ("moustache", "mustache"),
                ("aluminium", "aluminum"), ("ageing", "aging"), ("judgement", "judgment"), ("cosy", "cozy"), ("draught", "draft"), ("whilst", "while"), ("learnt", "learned"),
                ("spelt", "spelled"), ("burnt", "burned"), ("dreamt", "dreamed"), ("licence", "license"), ("practise", "practice"),
            };
            foreach (var (b, us) in swaps)
                for (int i = t.IndexOf(b, StringComparison.Ordinal); i >= 0; i = t.IndexOf(b, i + 1, StringComparison.Ordinal))
                    if (Same(t.Substring(0, i) + us + t.Substring(i + b.Length), a)) return true;
            return false;
            static bool Same(string x, string y) => string.Equals(x, y, StringComparison.Ordinal);
        }
    }
}
