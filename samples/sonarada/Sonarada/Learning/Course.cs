using System.Diagnostics.CodeAnalysis;
namespace Sonarada.Learning;

public record Word(string Et, string En, string Collection, string Example, string Translation);
public record Phrase(string Et, string En, string Hint, string Alternative = "");
public record Lesson(string Title, string Native, string Level, string Collection, string Introduction, Phrase[] Phrases);
[method: DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(CaseForm))]
public record CaseForm(string Name, string Native, string Form, string Meaning, string Example, string Translation);
public record Sound(string Letter, string Key, string Word, string Meaning, string Note);

public static class Course
{
    public static readonly Word[] Words = ParseWords("""
Everyday life|kodu|home|Ma lähen koju.|I am going home.
Everyday life|maja|house|See maja on vana.|This house is old.
Everyday life|võti|key|Kus mu võti on?|Where is my key?
Everyday life|raamat|book|Ma loen raamatut.|I am reading a book.
Everyday life|hommik|morning|Hommik on vaikne.|The morning is quiet.
Everyday life|tänav|street|See tänav on kitsas.|This street is narrow.
Everyday life|buss|bus|Buss tuleb kohe.|The bus is coming soon.
Everyday life|peatus|stop|Järgmine peatus on siin.|The next stop is here.
Everyday life|kell|clock; watch|Kell on seinal.|The clock is on the wall.
Everyday life|vesi|water|Vesi on külm.|The water is cold.
At the market|turg|market|Lähme turule.|Let's go to the market.
At the market|õun|apple|See õun on magus.|This apple is sweet.
At the market|leib|bread|Ma ostan leiba.|I am buying bread.
At the market|piim|milk|Piim on külmkapis.|The milk is in the fridge.
At the market|juust|cheese|Soovin natuke juustu.|I'd like some cheese.
At the market|hind|price|Mis on selle hind?|What is its price?
At the market|kott|bag|Mul on oma kott.|I have my own bag.
At the market|sularaha|cash|Mul ei ole sularaha.|I don't have any cash.
At the market|kallis|expensive; dear|See mantel on kallis.|This coat is expensive.
At the market|šokolaad|chocolate|Kas sulle meeldib šokolaad?|Do you like chocolate?
At the café|kohvik|café|Kohvik on avatud.|The café is open.
At the café|kohv|coffee|Üks kohv, palun.|One coffee, please.
At the café|tee|tea|Ma joon teed.|I am drinking tea.
At the café|supp|soup|Supp on kuum.|The soup is hot.
At the café|menüü|menu|Kas ma saaksin menüü?|Could I have the menu?
At the café|arve|bill|Palun arve.|The bill, please.
At the café|laud|table|See laud on vaba.|This table is free.
At the café|kook|cake|Kook maitseb hästi.|The cake tastes good.
At the café|lusikas|spoon|Mul on vaja lusikat.|I need a spoon.
At the café|taldrik|plate|Taldrik on laual.|The plate is on the table.
Working life|töö|work|Mul on täna palju tööd.|I have a lot of work today.
Working life|koosolek|meeting|Koosolek algab kell kümme.|The meeting starts at ten.
Working life|kolleeg|colleague|Ta on minu kolleeg.|They are my colleague.
Working life|kontor|office|Ma töötan kontoris.|I work in an office.
Working life|arvuti|computer|Mu arvuti on uus.|My computer is new.
Working life|kiri|letter|Ma kirjutan kirja.|I am writing a letter.
Working life|tähtaeg|deadline|Tähtaeg on reedel.|The deadline is on Friday.
Working life|küsimus|question|Mul on üks küsimus.|I have a question.
Working life|vastus|answer|Aitäh vastuse eest.|Thank you for the answer.
Working life|paus|break|Teeme väikese pausi.|Let's take a short break.
In good company|sõber|friend|Ta on hea sõber.|They are a good friend.
In good company|tere|hello|Tere, kuidas läheb?|Hello, how are you?
In good company|aitäh|thank you|Aitäh abi eest.|Thank you for your help.
In good company|palun|please; you're welcome|Palun istu.|Please sit down.
In good company|kohtumine|meeting; encounter|Ootan meie kohtumist.|I look forward to our meeting.
In good company|õhtu|evening|Ilusat õhtut!|Have a lovely evening!
In good company|küla|village|See küla asub mere ääres.|This village is by the sea.
In good company|žanr|genre|Mis žanr sulle meeldib?|What genre do you like?
In good company|nädalavahetus|weekend|Mida sa nädalavahetusel teed?|What are you doing this weekend?
In good company|kutse|invitation|Aitäh kutse eest.|Thank you for the invitation.
Outdoors|mets|forest|Me kõnnime metsas.|We are walking in the forest.
Outdoors|meri|sea|Meri on rahulik.|The sea is calm.
Outdoors|saar|island|Saaremaa on saar.|Saaremaa is an island.
Outdoors|kivi|stone|Rannas on suur kivi.|There is a large stone on the beach.
Outdoors|päike|sun|Päike paistab.|The sun is shining.
Outdoors|järv|lake|Järv on sügav.|The lake is deep.
Outdoors|öö|night|Öö on vaikne.|The night is quiet.
Outdoors|rada|path; trail|Rada viib metsa.|The path leads into the forest.
Outdoors|tuul|wind|Täna on tugev tuul.|The wind is strong today.
Outdoors|lumi|snow|Lumi katab maad.|Snow covers the ground.
""");
    static Word[] ParseWords(string rows) => rows.Split('\n').Select(line => line.Trim().Split('|'))
        .Select(x => new Word(x[1], x[2], x[0], x[3], x[4])).ToArray();

    public static readonly Lesson[] Lessons = [
        new("A morning in Tallinn", "Hommik Tallinnas", "A1", "Everyday life", "Greet a stranger, introduce yourself and find your way to a café in the Old Town.", [
            new("Tere hommikust", "Good morning", "Use hommikust in the morning greeting."),
            new("Minu nimi on Alex", "My name is Alex", "Start with minu nimi, then use on."),
            new("Kus on kohvik", "Where is the café?", "Kus asks where something is.", "Kus kohvik on"),
            new("Üks kohv palun", "One coffee, please", "Put palun before or after your order.", "Palun üks kohv")]),
        new("At the market", "Turul", "A1", "At the market", "Ask a price, buy some apples and pay at a market stall.", [
            new("Kui palju see maksab", "How much does this cost?", "Kui palju means how much.", "Kui palju maksab see"),
            new("Palun kilo õunu", "A kilo of apples, please", "Use the plural partitive õunu after kilo.", "Kilo õunu palun"),
            new("Kas kaardiga saab maksta", "Can I pay by card?", "Kaardiga means by card.", "Kas saab kaardiga maksta|Kas saab maksta kaardiga"),
            new("Mul on oma kott", "I have my own bag", "Mul on expresses possession.")]),
        new("A table for two", "Laud kahele", "A2", "At the café", "Reserve a table, order lunch and ask for the bill.", [
            new("Sooviksin lauda kahele", "I would like a table for two", "Sooviksin is a polite conditional."),
            new("Kas supp on kuum", "Is the soup hot?", "Begin a yes-or-no question with kas.", "Kas on supp kuum"),
            new("Ma joon teed", "I am drinking tea", "Tea is the object of an ongoing action."),
            new("Palun tooge arve", "Please bring the bill", "Tooge is the polite imperative.", "Tooge palun arve|Tooge arve palun")]),
        new("An office morning", "Hommik kontoris", "A2", "Working life", "Arrange a meeting and ask a colleague for help.", [
            new("Ma töötan kontoris", "I work in an office", "Use -s for being inside.", "Kontoris töötan ma"),
            new("Millal koosolek algab", "When does the meeting start?", "Millal asks when.", "Millal algab koosolek"),
            new("Mul on üks küsimus", "I have one question", "Mul on means I have."),
            new("Kas sa saad mind aidata", "Can you help me?", "Use mind as the object of aidata.", "Kas sa saad aidata mind")]),
        new("Making weekend plans", "Nädalavahetuse plaanid", "B1", "In good company", "Invite a friend, suggest a time and respond to an invitation.", [
            new("Kas läheme koos kinno", "Shall we go to the cinema together?", "Kinno shows movement into a cinema.", "Kas läheme kinno koos|Kas me koos kinno läheme"),
            new("Mulle sobib laupäev", "Saturday suits me", "Mulle means to me.", "Laupäev sobib mulle"),
            new("Kohtume pärast tööd", "Let's meet after work", "Pärast takes the partitive.", "Pärast tööd kohtume"),
            new("Aitäh kutse eest", "Thank you for the invitation", "Use eest to give the reason for thanks.")]),
        new("On the forest trail", "Metsarajal", "B1", "Outdoors", "Follow a trail and describe where you have been.", [
            new("Rada viib järveni", "The trail leads as far as the lake", "The ending -ni marks an endpoint."),
            new("Me tuleme metsast", "We are coming from the forest", "The ending -st means out of.", "Metsast tuleme me"),
            new("Kõnnime mööda rannikut", "We walk along the coast", "Mööda takes the partitive.", "Mööda rannikut kõnnime"),
            new("Pärast matka läheme koju", "After the hike we will go home", "Koju is the directional form.", "Läheme pärast matka koju|Läheme koju pärast matka")])
    ];

    public static readonly CaseForm[] Cases = [
        new("Nominative","nimetav","maja","a house","Maja on suur.","The house is large."),
        new("Genitive","omastav","maja","of a house","Maja uks on lahti.","The door of the house is open."),
        new("Partitive","osastav","maja","a house (partial object)","Me ehitame maja.","We are building a house."),
        new("Illative","sisseütlev","majasse","into a house","Ta astub majasse.","They step into the house."),
        new("Inessive","seesütlev","majas","in a house","Ma elan selles majas.","I live in this house."),
        new("Elative","seestütlev","majast","out of a house","Ta tuleb majast.","They come out of the house."),
        new("Allative","alaleütlev","majale","onto a house","Majale ehitatakse uus katus.","A new roof is being built on the house."),
        new("Adessive","alalütlev","majal","on a house","Majal on punane katus.","The house has a red roof."),
        new("Ablative","alaltütlev","majalt","off a house","Majalt eemaldati silt.","A sign was removed from the house."),
        new("Translative","saav","majaks","into a house (result)","Kuur ehitati ümber majaks.","The shed was converted into a house."),
        new("Terminative","rajav","majani","as far as a house","Rada viib majani.","The path leads as far as the house."),
        new("Essive","olev","majana","as a house","Hoonet kasutatakse majana.","The building is used as a house."),
        new("Abessive","ilmaütlev","majata","without a house","Pere jäi majata.","The family was left without a house."),
        new("Comitative","kaasaütlev","majaga","with a house","Ostsime krundi koos majaga.","We bought a plot of land with a house.")
    ];
    public static readonly Sound[] Sounds = [
        new("õ","oun","õun","apple","Keep your lips unrounded. Begin with a back vowel, then glide toward u."),
        new("ä","kaes","käsi","hand","Open your mouth and keep the tongue forward, near the vowel in English cat."),
        new("ö","oo","öö","night","Hold a mid front vowel with rounded lips. The doubled letter signals a long vowel."),
        new("ü","kyla","küla","village","Keep your tongue in the position for i and round your lips."),
        new("a","maja","maja","house","Open your mouth for a low, unrounded vowel. Stress the first syllable."),
        new("e","meri","meri","sea","Use a clear mid front vowel. Keep its quality steady."),
        new("i","kivi","kivi","stone","Raise the front of your tongue for a short, clear vowel."),
        new("o","kodu","kodu","home","Round your lips for a mid back vowel. Avoid an English-style glide."),
        new("u","uni","uni","sleep","Keep your lips rounded and the back of your tongue high."),
        new("š","shokolaad","šokolaad","chocolate","This loanword begins with a sound like English sh."),
        new("ž","zhanr","žanr","genre","Use the voiced sound in the middle of English measure.")
    ];
    public static readonly Dictionary<string, string> AudioKeys = Sounds.ToDictionary(s => s.Word, s => s.Key)
        .Concat(new Dictionary<string, string> { ["mets"] = "mets", ["tere"] = "tere", ["aitäh"] = "aitah", ["kohv"] = "kohv", ["töö"] = "too", ["sõber"] = "sober", ["palun"] = "palun", ["leib"] = "leib", ["raamat"] = "raamat", ["päike"] = "paike" }).ToDictionary();
}
