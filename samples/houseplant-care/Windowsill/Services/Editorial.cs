using System;
using System.Collections.Generic;
using System.Linq;
using Windowsill.Models;

namespace Windowsill.Services;

/// <summary>
/// The curated pools of headlines, checklists, notes and tips.
/// <see cref="Shuffle"/> deals a fresh hand from them for each visit.
/// </summary>
public static class Editorial
{
    private static readonly string[] ThirstyHeadlines =
    [
        "Your pots are running on empty.",
        "Today is a watering day. No debate.",
        "The soil has gone quiet. Time to pour.",
        "Leaves are asking politely. Answer them.",
        "Fill the can. The whole shelf is parched.",
        "A long drink, then leave them be."
    ];

    private static readonly string[] CheckHeadlines =
    [
        "Not sure yet. Let your finger decide.",
        "Somewhere between fine and thirsty.",
        "Poke first, pour second.",
        "A two-knuckle kind of day.",
        "The top looks dry. The truth is deeper.",
        "Maybe water. Definitely check."
    ];

    private static readonly string[] MistHeadlines =
    [
        "Roots are fine. The air is the problem.",
        "Skip the can, reach for the mister.",
        "Dry air day: a little fog goes a long way.",
        "Leaves want a spritz, not a soak.",
        "Heating on, humidity gone. Mist.",
        "Water the air, not the soil."
    ];

    private static readonly string[] RestHeadlines =
    [
        "Nothing to do. Admire your work.",
        "Hands off. They're happy.",
        "Put the watering can down, slowly.",
        "A good day to simply look at them.",
        "Soil's damp, light's kind, you're free.",
        "The best care today is none at all."
    ];

    private static readonly ChecklistEntry[] ThirstyChecklist =
    [
        new("Water slowly until it runs from the drainage holes.", Necessity.Essential),
        new("Empty saucers after twenty minutes. No wet feet.", Necessity.Essential),
        new("Use room-temperature water, never straight from a cold tap.", Necessity.Essential),
        new("Start with the thirstiest: ferns, calatheas, peace lilies.", Necessity.Helpful),
        new("Bottom-water any pot where soil has pulled from the edge.", Necessity.Helpful),
        new("Wipe splashes off leaves so they don't spot.", Necessity.Optional),
        new("Write today's date on the pot tag.", Necessity.Optional)
    ];

    private static readonly ChecklistEntry[] CheckChecklist =
    [
        new("Push a finger two knuckles into the soil of each pot.", Necessity.Essential),
        new("Water only the pots that feel dry at that depth.", Necessity.Essential),
        new("Lift the pot. A light pot is a thirsty pot.", Necessity.Helpful),
        new("Leave succulents and snake plants out of this round.", Necessity.Helpful),
        new("Look for soil shrinking away from the pot edge.", Necessity.Helpful),
        new("Slide in a wooden skewer. Clean means dry.", Necessity.Optional),
        new("Loosen crusted topsoil with a fork.", Necessity.Optional)
    ];

    private static readonly ChecklistEntry[] MistChecklist =
    [
        new("Mist tropical foliage in the morning with a fine spray.", Necessity.Essential),
        new("Keep the watering can on the shelf today.", Necessity.Essential),
        new("Group humidity lovers together so they share moisture.", Necessity.Helpful),
        new("Top up pebble trays with fresh water.", Necessity.Helpful),
        new("Move plants a little away from radiators and vents.", Necessity.Helpful),
        new("Wipe dust off broad leaves with a damp cloth.", Necessity.Optional),
        new("Skip misting fuzzy leaves such as African violets.", Necessity.Optional)
    ];

    private static readonly ChecklistEntry[] RestChecklist =
    [
        new("Leave the soil alone. No top-ups, no \"just a splash\".", Necessity.Essential),
        new("Turn each pot a quarter so growth stays even.", Necessity.Helpful),
        new("Snip off yellowed or crisp leaves at the base.", Necessity.Helpful),
        new("Check under a few leaves for uninvited guests.", Necessity.Helpful),
        new("Dust the leaves so they can drink in the light.", Necessity.Optional),
        new("Take a photo. Future you will enjoy the comparison.", Necessity.Optional),
        new("Rinse out the watering can and let it dry.", Necessity.Optional)
    ];

    private static readonly string[] ThirstySoil =
    [
        "Soil that has gone pale and pulled from the pot rim needs a slow soak, not a splash.",
        "Water in two passes a few minutes apart so dry compost can actually absorb it.",
        "Terracotta pots dry faster than glazed or plastic ones. Give them first turn.",
        "If water races straight through, the root ball is too dry: stand the pot in a bowl for ten minutes."
    ];

    private static readonly string[] CheckSoil =
    [
        "The top inch lies. Moisture two knuckles down is what the roots feel.",
        "Dark, cool, slightly clinging soil means wait another day or two.",
        "Small pots and sunny spots dry first. Large pots in shade can go twice as long.",
        "When in doubt, wait. Most houseplants forgive a dry day sooner than a soggy week."
    ];

    private static readonly string[] MistSoil =
    [
        "The soil still holds enough water. It's the leaf tips that feel the dry air.",
        "Misting lifts humidity for minutes, pebble trays for hours. Use both on dry days.",
        "Wet soil plus dry air is a recipe for gnats. Resist the watering can.",
        "Brown, crisp leaf edges usually point to dry air, not dry roots."
    ];

    private static readonly string[] RestSoil =
    [
        "Evenly damp soil and steady light: roots are doing their quiet work.",
        "Overwatering is the number one houseplant killer. Doing nothing is a skill.",
        "Let the top of the soil dry a little between drinks. Roots need air too.",
        "If a saucer still holds water from last time, tip it out and walk away."
    ];

    private static readonly string[] ThirstyDayNotes =
    [
        "Fill the can the night before.",
        "Soak, drain, done.",
        "Give every pot a proper drink.",
        "Water early, then let them be.",
        "Slow pour, twice round."
    ];

    private static readonly string[] CheckDayNotes =
    [
        "Finger first, can second.",
        "Lift a pot or two.",
        "Only the dry ones drink.",
        "Poke the soil before breakfast.",
        "Trust the knuckle test."
    ];

    private static readonly string[] MistDayNotes =
    [
        "A few puffs with the mister.",
        "Leaves only, soil stays dry.",
        "Top up the pebble tray.",
        "Fine spray, morning light.",
        "Fog the ferns."
    ];

    private static readonly string[] RestDayNotes =
    [
        "Nothing needed. Enjoy.",
        "Hands in pockets today.",
        "Just say hello.",
        "Let them get on with it.",
        "Day off for both of you."
    ];

    private static readonly string[] GeneralTips =
    [
        "Rainwater or yesterday's tap water beats fresh cold tap.",
        "Yellow lower leaves? Usually too wet, not too dry.",
        "A chopstick left in the pot is the cheapest moisture meter.",
        "Plants lean toward light. Turn them and they'll straighten.",
        "Water in the morning so leaves dry before night.",
        "Drooping at noon, perky by evening? That's heat, not thirst.",
        "Bigger pot, slower drying. Don't up-pot a struggling plant.",
        "Dusty leaves are shaded leaves. Wipe them monthly.",
        "New plant? Give it two weeks before repotting.",
        "Brown tips are old news. Watch the newest leaf instead.",
        "Group plants together: they make their own humid pocket.",
        "Curtains closed all day means low light, whatever the window.",
        "Cold draughts hurt more than cold rooms.",
        "Ferns forgive almost anything except drying out completely.",
        "A heavy pot is a happy pot. Lift before you pour.",
        "Succulents want a flood, then a drought."
    ];

    private static readonly string[] WinterTips =
    [
        "Winter rule: water half as often, never half-heartedly.",
        "Keep leaves from touching cold glass at night.",
        "Short days mean slow roots. Let the soil dry further down."
    ];

    private static readonly string[] SpringTips =
    [
        "Spring is repotting season. Roots circling? Size up.",
        "New growth means the feeding season has begun.",
        "Longer days wake thirsty roots. Check twice as often."
    ];

    private static readonly string[] SummerTips =
    [
        "In a heatwave, water at dawn or dusk.",
        "South windows can scorch. A sheer curtain helps.",
        "Small pots can need a drink every other day in high summer."
    ];

    private static readonly string[] AutumnTips =
    [
        "Shorter days: ease off the watering can week by week.",
        "Bring summer-holiday plants indoors before the first cold night.",
        "Stop feeding now and let growth slow on its own."
    ];

    public static EditorialDeck Shuffle(Random rng)
    {
        var tiers = new Dictionary<CareTier, TierEditorial>
        {
            [CareTier.ThirstyNow] = Deal(rng, ThirstyHeadlines, ThirstyChecklist, ThirstySoil, ThirstyDayNotes),
            [CareTier.CheckSoil] = Deal(rng, CheckHeadlines, CheckChecklist, CheckSoil, CheckDayNotes),
            [CareTier.MistOnly] = Deal(rng, MistHeadlines, MistChecklist, MistSoil, MistDayNotes),
            [CareTier.RestEasy] = Deal(rng, RestHeadlines, RestChecklist, RestSoil, RestDayNotes)
        };

        var seasonTips = new Dictionary<Season, IReadOnlyList<string>>
        {
            [Season.Winter] = Shuffled(rng, WinterTips),
            [Season.Spring] = Shuffled(rng, SpringTips),
            [Season.Summer] = Shuffled(rng, SummerTips),
            [Season.Autumn] = Shuffled(rng, AutumnTips)
        };

        return new EditorialDeck(tiers, Shuffled(rng, GeneralTips), seasonTips);
    }

    private static TierEditorial Deal(
        Random rng,
        string[] headlines,
        ChecklistEntry[] checklist,
        string[] soilNotes,
        string[] dayNotes)
    {
        // Four checklist items: at least one essential, then a random mix, shown most necessary first.
        var essentials = Shuffled(rng, checklist.Where(c => c.Necessity == Necessity.Essential).ToArray());
        var picked = new List<ChecklistEntry> { essentials[0] };
        foreach (var entry in Shuffled(rng, checklist))
        {
            if (picked.Count == 4)
                break;
            if (!picked.Contains(entry))
                picked.Add(entry);
        }

        return new TierEditorial(
            Shuffled(rng, headlines),
            picked.OrderBy(c => c.Necessity).ToList(),
            Shuffled(rng, soilNotes).Take(2).ToList(),
            Shuffled(rng, dayNotes));
    }

    private static List<T> Shuffled<T>(Random rng, IReadOnlyList<T> source)
    {
        var list = source.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }
}
