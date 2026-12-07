using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Media;
using DeliPos.Models;

namespace DeliPos.Services;

/// <summary>Everything the shop knows at opening time. All of it is fictional and generated in code.</summary>
public sealed class Store
{
    public const string Brand = "Bottega Olivastro";
    public const string Terminal = "Banco 02";
    public const string Cashier = "Ilaria Montesanto";
    public const string MorningCashier = "Tommaso Bellandi";

    public List<Category> Categories { get; } = [];
    public List<Product> Products { get; } = [];
    public List<Customer> Customers { get; } = [];
    public List<Reward> Rewards { get; } = [];
    public List<GiftVoucher> Vouchers { get; } = [];
    public List<TareOption> Tares { get; } = [];

    private Category _bakery = null!, _cheese = null!, _cured = null!, _produce = null!, _pantry = null!, _coffee = null!, _drinks = null!;
    private int _seq;

    public Store()
    {
        BuildCategories();
        BuildProducts();
        BuildLoyalty();

        Tares.Add(new TareOption { Name = "No container", Grams = 0 });
        Tares.Add(new TareOption { Name = "Waxed paper", Grams = 6 });
        Tares.Add(new TareOption { Name = "Deli tub", Grams = 22 });
        Tares.Add(new TareOption { Name = "Glass jar", Grams = 185 });
    }

    private void BuildCategories()
    {
        _bakery = new Category("bakery", "Bakery", "Il Forno", "#B98233", "cat-bakery", "Baked before dawn in the wood oven behind the shop.");
        _cheese = new Category("cheese", "Cheese", "I Formaggi", "#C9A227", "cat-cheese", "Cut to order from wheels matured in our own cellar.");
        _cured = new Category("charcuterie", "Charcuterie", "I Salumi", "#A24A3C", "cat-charcuterie", "Sliced by hand on the Berkel, paper between every layer.");
        _produce = new Category("produce", "Fresh Produce", "L'Orto", "#6C8A3B", "cat-produce", "From the Thursday market and four growers we know by name.");
        _pantry = new Category("pantry", "Pantry", "La Dispensa", "#8C6A45", "cat-pantry", "Small-batch jars, tins and bottles for the shelf at home.");
        _coffee = new Category("coffee", "Coffee", "Il Caffè", "#5E4735", "cat-coffee", "Roasted weekly, pulled at the bar or weighed to take away.");
        _drinks = new Category("beverages", "Beverages", "La Cantina", "#7B3040", "cat-beverages", "Growers' wines, bitters and old-fashioned sodas.");
        Categories.AddRange([_bakery, _cheese, _cured, _produce, _pantry, _coffee, _drinks]);
    }

    private void P(Category c, string sku, string name, string origin, string desc, decimal price, string art,
        string c1, string c2, decimal stock, int pop = 0, bool kg = false, string unit = "each",
        string? badge = null, string? variant = null, decimal? tax = null)
    {
        _seq++;
        var defaultTax = c == _cured || c == _pantry ? 0.10m : c == _coffee || c == _drinks ? 0.22m : 0.04m;
        Products.Add(new Product
        {
            Sku = sku,
            Barcode = "80" + (41730000000 + _seq * 7919L % 9999999).ToString(CultureInfo.InvariantCulture),
            Name = name,
            Origin = origin,
            Description = desc,
            Category = c,
            Price = price,
            ByWeight = kg,
            Unit = unit,
            TaxRate = tax ?? defaultTax,
            Art = art,
            C1 = Color.Parse(c1),
            C2 = Color.Parse(c2),
            Badge = badge,
            Variant = variant,
            Popularity = pop,
            Stock = stock
        });
    }

    private void BuildProducts()
    {
        // ── Il Forno ────────────────────────────────────────────────────────────
        P(_bakery, "BK-101", "Pane di Altamura a Lievito Madre", "Altamura, Puglia", "Durum-wheat sourdough, 72-hour ferment, blistered crust.", 6.80m, "loaf", "#B9782F", "#E9C98C", 14, 62, unit: "1 kg loaf");
        P(_bakery, "BK-102", "Filone Rustico ai Sette Cereali", "Val di Non, Trentino", "Seeded country loaf with rye, spelt and toasted flax.", 5.20m, "filone", "#9A6A32", "#E3C48A", 9, 30, unit: "600 g");
        P(_bakery, "BK-103", "Focaccia Genovese all'Olio Nuovo", "Recco, Liguria", "Dimpled, salted and drenched in this season's oil.", 16.00m, "focaccia", "#E2B25A", "#6C8A3B", 4.6m, 71, kg: true);
        P(_bakery, "BK-104", "Focaccia Rossa ai Datterini", "Recco, Liguria", "The same dough under slow-roasted datterini and oregano.", 18.50m, "focaccia", "#D98A4A", "#C0392B", 2.9m, 28, kg: true, variant: "Rossa");
        P(_bakery, "BK-105", "Ciabatta di Semola", "Adria, Veneto", "Open crumb, floury crust; made for prosciutto.", 3.40m, "ciabatta", "#D8B272", "#F3E2BD", 18, 44, unit: "350 g");
        P(_bakery, "BK-106", "Grissini Stirati al Sesamo", "Torino, Piemonte", "Hand-pulled breadsticks rolled in toasted sesame.", 4.90m, "grissini", "#D9A85B", "#8C6A45", 22, 25, unit: "200 g");
        P(_bakery, "BK-107", "Cornetto alla Crema di Pistacchio", "Bronte, Sicilia", "Laminated with cultured butter, filled to order.", 2.80m, "cornetto", "#D9973F", "#8DA246", 16, 88);
        P(_bakery, "BK-108", "Cantucci alle Mandorle di Noto", "Prato, Toscana", "Twice-baked almond biscuits for dipping in vin santo.", 7.50m, "biscotti", "#D2A25C", "#8A5A2B", 20, 21, unit: "250 g");
        P(_bakery, "BK-109", "Crostata di Visciole", "Cantiano, Marche", "Shortcrust lattice over sour-cherry preserve.", 14.00m, "crostata", "#D9A654", "#8E2330", 3, 14, unit: "serves 6");
        P(_bakery, "BK-110", "Panettone al Bergamotto Candito", "Milano, Lombardia", "36-hour dough, candied bergamot, no raisins.", 34.00m, "panettone", "#C98A3B", "#F1D9A0", 7, 33, unit: "1 kg", badge: "Stagionale");

        // ── I Formaggi ──────────────────────────────────────────────────────────
        P(_cheese, "CH-201", "Parmigiano Reggiano 36 Mesi Vacche Rosse", "Reggio Emilia", "Red-cow milk, crystalline and brothy after three years.", 42.00m, "wedge", "#E8C877", "#B88A2E", 6.4m, 80, kg: true);
        P(_cheese, "CH-202", "Parmigiano Reggiano 24 Mesi", "Parma, Emilia", "The kitchen wheel: sweeter, for grating and risotto.", 32.00m, "wedge", "#F0D892", "#C79A3A", 8.2m, 52, kg: true, variant: "24 mesi");
        P(_cheese, "CH-203", "Pecorino di Fossa Sant'Agata", "Sogliano, Romagna", "Sheep's milk aged three months sealed in a tufa pit.", 38.50m, "wheel", "#D9B25E", "#8C6A2E", 3.1m, 26, kg: true);
        P(_cheese, "CH-204", "Gorgonzola Dolce al Cucchiaio", "Novara, Piemonte", "Spoonable blue, sweet cream and a peppery vein.", 24.00m, "blue", "#F2E9CF", "#5E7F86", 2.7m, 39, kg: true);
        P(_cheese, "CH-205", "Burrata di Andria", "Andria, Puglia", "Tied this morning; stracciatella and cream inside.", 5.90m, "burrata", "#FBF6EA", "#6C8A3B", 11, 91, unit: "200 g");
        P(_cheese, "CH-206", "Mozzarella di Bufala Campana", "Paestum, Campania", "Porcelain skin, milky and faintly sour.", 4.80m, "mozzarella", "#FAF5E8", "#C9D4C0", 15, 76, unit: "250 g");
        P(_cheese, "CH-207", "Taleggio di Grotta", "Val Taleggio, Lombardia", "Washed rind, cave-ripened, yielding at the edge.", 26.00m, "block", "#EBD9A8", "#C88A4A", 2.2m, 31, kg: true);
        P(_cheese, "CH-208", "Ricotta di Pecora Fresca", "Viterbo, Lazio", "Still warm on Tuesdays and Fridays.", 3.90m, "ricotta", "#FCF8EE", "#B9A27A", 9, 40, unit: "300 g");
        P(_cheese, "CH-209", "Robiola Tre Latti", "Roccaverano, Langhe", "Cow, goat and sheep; bloomy, lemony, soft.", 6.40m, "robiola", "#F6EDD6", "#D9C79A", 4, 22, unit: "280 g");
        P(_cheese, "CH-210", "Caciocavallo Podolico Stagionato", "Potenza, Basilicata", "Hung in pairs for a year; grassy and sharp.", 44.00m, "caciocavallo", "#E3BE6A", "#9A7230", 1.9m, 12, kg: true, badge: "Raro");
        P(_cheese, "CH-211", "Stracchino Cremoso", "Bergamo, Lombardia", "Rindless, spreadable, eaten within the week.", 3.60m, "block", "#FBF7EC", "#E6DDC6", 0, 18, unit: "200 g", variant: "Fresco");

        // ── I Salumi ────────────────────────────────────────────────────────────
        P(_cured, "SA-301", "Prosciutto di San Daniele 20 Mesi", "San Daniele, Friuli", "Sweet, silky, cured by mountain and sea air.", 48.00m, "prosciutto", "#B85546", "#F0D6B8", 5.3m, 84, kg: true);
        P(_cured, "SA-302", "Prosciutto di Parma 30 Mesi Riserva", "Langhirano, Emilia", "Longer on the bone: deeper, nuttier, drier.", 58.00m, "prosciutto", "#9E4038", "#EBD0AE", 3.4m, 47, kg: true, variant: "30 mesi");
        P(_cured, "SA-303", "Culatello di Zibello", "Zibello, Bassa Parmense", "The heart of the leg, aged in river-fog cellars.", 96.00m, "culatello", "#8E3A36", "#C9A47A", 1.2m, 16, kg: true, badge: "Raro");
        P(_cured, "SA-304", "Finocchiona Toscana", "Greve in Chianti", "Coarse salame perfumed with wild fennel seed.", 32.00m, "salami", "#A24A3C", "#F1E3D0", 3.8m, 55, kg: true);
        P(_cured, "SA-305", "Salame Felino", "Felino, Emilia", "Slender, sweet, sliced on the diagonal.", 34.00m, "salami", "#B4584A", "#F4E7D6", 2.6m, 36, kg: true, variant: "Felino");
        P(_cured, "SA-306", "Mortadella Classica al Pistacchio", "Bologna, Emilia", "Silk-fine, studded with Bronte pistachio.", 22.00m, "mortadella", "#E7A7A0", "#8DA246", 6.0m, 73, kg: true);
        P(_cured, "SA-307", "Bresaola Punta d'Anca", "Chiavenna, Valtellina", "Air-dried beef, lean and ruby, with juniper.", 52.00m, "bresaola", "#7E2B33", "#B4545A", 2.0m, 29, kg: true);
        P(_cured, "SA-308", "Guanciale Stagionato al Pepe", "Amatrice, Lazio", "Cheek, not belly. The only fat for carbonara.", 26.00m, "slab", "#F0D9C4", "#A9504A", 3.3m, 41, kg: true);
        P(_cured, "SA-309", "'Nduja di Spilinga", "Spilinga, Calabria", "Spreadable, smoked, properly hot.", 8.90m, "jar", "#B93A26", "#F1E3D0", 12, 34, unit: "180 g jar");
        P(_cured, "SA-310", "Speck dell'Alto Adige", "Val Venosta, Alto Adige", "Lightly smoked over beech, then mountain-aged.", 36.00m, "slab", "#9A3F3A", "#E8C9A8", 2.8m, 27, kg: true, variant: "Affumicato");
        P(_cured, "SA-311", "Lardo di Colonnata", "Colonnata, Toscana", "Cured in marble basins with rosemary and garlic.", 38.00m, "slab", "#F8EFE2", "#E2B7AE", 0.6m, 11, kg: true, variant: "Lardo");

        // ── L'Orto ──────────────────────────────────────────────────────────────
        P(_produce, "PR-401", "Pomodori Datterini di Pachino", "Pachino, Sicilia", "Small, date-sweet, still on the vine.", 7.80m, "tomatoes", "#C8392B", "#5F8B3A", 7.5m, 68, kg: true);
        P(_produce, "PR-402", "Limoni di Amalfi Sfusato", "Amalfi, Campania", "Thick fragrant peel, hardly any pips.", 5.60m, "lemon", "#EBC634", "#5F8B3A", 9.0m, 49, kg: true);
        P(_produce, "PR-403", "Carciofi Violetti di Sant'Erasmo", "Laguna di Venezia", "Tender violet artichokes from the lagoon island.", 1.90m, "artichoke", "#7A8F4A", "#7B4B7E", 26, 23);
        P(_produce, "PR-404", "Basilico Genovese in Vaso", "Pra', Liguria", "Small-leaved and sweet. Keep it on the windowsill.", 3.20m, "basil", "#4E8B3A", "#B4643C", 13, 37, unit: "pot");
        P(_produce, "PR-405", "Fichi Neri di Cosenza", "Cosenza, Calabria", "Split-ripe black figs. Two weeks a year.", 14.00m, "fig", "#4A2F4E", "#B5475B", 1.8m, 19, kg: true, badge: "Stagionale");
        P(_produce, "PR-406", "Radicchio Tardivo di Treviso", "Treviso, Veneto", "Forced in spring water; crisp and bitter.", 12.50m, "radicchio", "#8E2B4A", "#F4EEDF", 3.4m, 17, kg: true);
        P(_produce, "PR-407", "Funghi Porcini Freschi", "Borgotaro, Appennino", "Foraged yesterday, brushed, never washed.", 48.00m, "porcini", "#9A6B3F", "#F0E2C4", 0.7m, 24, kg: true, badge: "Stagionale");
        P(_produce, "PR-408", "Arance Tarocco di Ribera", "Ribera, Sicilia", "Blood-streaked, thin-skinned, very juicy.", 3.90m, "orange", "#E8862E", "#C0392B", 12.0m, 45, kg: true);
        P(_produce, "PR-409", "Aglio Rosso di Nubia", "Paceco, Sicilia", "Red-skinned garlic, twelve cloves, real heat.", 1.60m, "garlic", "#F4EDE0", "#A6506A", 30, 20, unit: "head");
        P(_produce, "PR-410", "Cipolle Rosse di Tropea", "Tropea, Calabria", "Sweet red onions plaited into a treccia.", 6.50m, "onion", "#A2436A", "#D9B37A", 8, 15, unit: "plait");

        // ── La Dispensa ─────────────────────────────────────────────────────────
        P(_pantry, "PA-501", "Olio Extravergine Taggiasca Monocultivar", "Imperia, Liguria", "Delicate, almond-sweet, pressed in November.", 24.00m, "oil", "#3F4A22", "#E9DFC2", 18, 66, unit: "500 ml", tax: 0.04m);
        P(_pantry, "PA-502", "Olio Extravergine Nocellara del Belice", "Castelvetrano, Sicilia", "Green tomato leaf and a peppery finish.", 13.50m, "oil", "#55622A", "#F1D36B", 15, 31, unit: "250 ml", variant: "250 ml", tax: 0.04m);
        P(_pantry, "PA-503", "Aceto Balsamico Tradizionale 12 Anni", "Modena, Emilia", "Barrel-aged in the attic; a few drops, no more.", 68.00m, "balsamic", "#2A1A16", "#B5532F", 5, 13, unit: "100 ml");
        P(_pantry, "PA-504", "Spaghettoni di Gragnano al Bronzo", "Gragnano, Campania", "Bronze-drawn, dried slowly for 48 hours.", 4.60m, "pasta", "#E6C56A", "#2F4A6B", 34, 78, unit: "500 g", tax: 0.04m);
        P(_pantry, "PA-505", "Paccheri di Gragnano", "Gragnano, Campania", "Wide tubes that hold a ragù like a spoon.", 4.90m, "pasta", "#E9CB78", "#A6483A", 21, 35, unit: "500 g", variant: "Paccheri", tax: 0.04m);
        P(_pantry, "PA-506", "Riso Carnaroli Riserva", "Vercelli, Piemonte", "Aged a year in the husk for a firmer risotto.", 7.20m, "ricebag", "#F1E8D2", "#5C7A46", 17, 28, unit: "1 kg");
        P(_pantry, "PA-507", "Passata di San Marzano", "Agro Sarnese, Campania", "Tomato, a basil leaf, nothing else.", 4.20m, "passata", "#C43A2A", "#F3E6C8", 27, 57, unit: "680 g");
        P(_pantry, "PA-508", "Pesto Genovese al Mortaio", "Genova, Liguria", "Pounded in marble: basil, pine nut, pecorino.", 8.40m, "jar", "#5E8A32", "#F4EBD2", 10, 48, unit: "180 g jar");
        P(_pantry, "PA-509", "Colatura di Alici di Cetara", "Cetara, Costa d'Amalfi", "Amber anchovy essence, aged in chestnut barrels.", 19.00m, "flask", "#B5722A", "#F1E3C4", 6, 12, unit: "100 ml");
        P(_pantry, "PA-510", "Filetti di Alici sott'Olio", "Cetara, Costa d'Amalfi", "Hand-filleted spring anchovies in olive oil.", 9.80m, "tin", "#2F5F7A", "#E8C55A", 14, 26, unit: "90 g tin");
        P(_pantry, "PA-511", "Ventresca di Tonno Rosso", "Favignana, Sicilia", "Belly cut of bluefin, packed by hand.", 16.50m, "tin", "#A6483A", "#F1E3C4", 4, 18, unit: "200 g tin", variant: "Ventresca");
        P(_pantry, "PA-512", "Miele di Castagno", "Val Susa, Piemonte", "Dark chestnut honey, bitter-sweet and resinous.", 11.00m, "jar", "#A8651E", "#F6E3A8", 9, 20, unit: "400 g jar");
        P(_pantry, "PA-513", "Crema di Nocciole Tonda Gentile", "Cortemilia, Langhe", "Sixty per cent hazelnut. No palm oil, ever.", 12.80m, "jar", "#6B4226", "#E9D3A6", 11, 42, unit: "250 g jar");
        P(_pantry, "PA-514", "Gianduiotti Artigianali", "Torino, Piemonte", "Twelve foil-wrapped ingots of gianduia.", 15.00m, "chocbox", "#6B3A2A", "#D9A441", 8, 30, unit: "box of 12");
        P(_pantry, "PA-515", "Torrone Morbido alle Mandorle", "Cremona, Lombardia", "Soft nougat, wildflower honey, whole almonds.", 9.50m, "torrone", "#F4E6C6", "#B98233", 12, 22, unit: "200 g bar", badge: "Stagionale");
        P(_pantry, "PA-516", "Capperi di Pantelleria sotto Sale", "Pantelleria, Sicilia", "Small, firm capers cured in sea salt.", 6.90m, "jar", "#6E7A3A", "#F4F0E4", 16, 16, unit: "150 g jar");

        // ── Il Caffè ────────────────────────────────────────────────────────────
        P(_coffee, "CF-601", "Espresso della Casa", "Al banco", "Pulled short on the lever machine.", 1.40m, "espresso", "#F7F1E4", "#4A2E20", 200, 95, unit: "al banco", tax: 0.10m);
        P(_coffee, "CF-602", "Cappuccino", "Al banco", "Whole milk from Val Taleggio, properly dry foam.", 1.90m, "cappuccino", "#F7F1E4", "#B98A5E", 200, 90, unit: "al banco", tax: 0.10m);
        P(_coffee, "CF-603", "Miscela Bottega in Grani", "Tostato a Trieste", "House blend: chocolate, toasted hazelnut.", 9.80m, "coffeebag", "#2F3A1F", "#D8B26A", 19, 58, unit: "250 g");
        P(_coffee, "CF-604", "Miscela Bottega in Grani 1 kg", "Tostato a Trieste", "The same blend, for the serious household.", 34.00m, "coffeebag", "#2F3A1F", "#B5532F", 6, 17, unit: "1 kg", variant: "1 kg");
        P(_coffee, "CF-605", "Monorigine Etiopia Sidamo", "Tostato a Trieste", "Washed heirloom: jasmine, bergamot, apricot.", 13.50m, "coffeebag", "#B5532F", "#F3E2BD", 8, 24, unit: "250 g");
        P(_coffee, "CF-606", "Macinato per Moka", "Tostato a Napoli", "Dark Neapolitan roast ground for the stovetop.", 8.90m, "coffeetin", "#8E2B2B", "#E6C36A", 13, 38, unit: "250 g tin");
        P(_coffee, "CF-607", "Decaffeinato ad Acqua", "Tostato a Trieste", "Water-process decaf that still tastes of coffee.", 10.50m, "coffeebag", "#4F6B7A", "#EFE4CC", 3, 11, unit: "250 g", variant: "Decaf");
        P(_coffee, "CF-608", "Caffè Sfuso in Grani", "Tostato a Trieste", "Scooped from the hopper and weighed to order.", 38.00m, "beans", "#4A2E20", "#7A4B32", 5.5m, 32, kg: true);

        // ── La Cantina ──────────────────────────────────────────────────────────
        P(_drinks, "BV-701", "Barolo Bricco delle Viole 2019", "La Morra, Piemonte", "Nebbiolo from a high, cool vineyard. Rose and tar.", 54.00m, "wine", "#2B1A1F", "#E9DFC2", 9, 27, unit: "750 ml");
        P(_drinks, "BV-702", "Chianti Classico Riserva 2020", "Radda, Toscana", "Sangiovese, sour cherry, a long dusty finish.", 28.00m, "wine", "#3A1D22", "#B5532F", 14, 43, unit: "750 ml", variant: "Riserva");
        P(_drinks, "BV-703", "Vermentino di Gallura", "Gallura, Sardegna", "Saline and herbal, grown on granite sand.", 18.50m, "wine", "#7E8A4A", "#F3EBD2", 12, 33, unit: "750 ml", variant: "Bianco");
        P(_drinks, "BV-704", "Franciacorta Brut Satèn", "Erbusco, Lombardia", "All chardonnay, creamy mousse, 30 months on lees.", 36.00m, "sparkling", "#2F3A1F", "#D9B24C", 7, 21, unit: "750 ml");
        P(_drinks, "BV-705", "Prosecco Col Fondo", "Valdobbiadene, Veneto", "Bottle-fermented, cloudy, bone dry.", 16.00m, "sparkling", "#5A6B3A", "#EFE4CC", 20, 59, unit: "750 ml", variant: "Col Fondo");
        P(_drinks, "BV-706", "Vermouth Rosso di Torino", "Torino, Piemonte", "Wormwood, orange peel and vanilla on moscato.", 22.00m, "spirit", "#6B2A22", "#E6C36A", 10, 19, unit: "750 ml");
        P(_drinks, "BV-707", "Amaro alle Erbe Alpine", "Bormio, Valtellina", "Gentian, pine buds and thirty mountain herbs.", 26.00m, "spirit", "#2E3A2A", "#C7A14A", 6, 14, unit: "700 ml", variant: "Amaro");
        P(_drinks, "BV-708", "Limoncello di Sorrento", "Sorrento, Campania", "Sfusato peel steeped for forty days.", 19.50m, "spirit", "#E6C936", "#5F8B3A", 11, 25, unit: "500 ml", variant: "Limoncello");
        P(_drinks, "BV-709", "Chinotto di Savona", "Savona, Liguria", "Bitter-orange soda the colour of cola.", 3.20m, "softbottle", "#3A2418", "#D9A441", 36, 50, unit: "275 ml");
        P(_drinks, "BV-710", "Aranciata Amara di Sicilia", "Ribera, Sicilia", "Blood-orange juice, a little sugar, lots of fizz.", 3.20m, "softbottle", "#E07A2A", "#F6E3A8", 31, 54, unit: "275 ml", variant: "Aranciata");
        P(_drinks, "BV-711", "Acqua Minerale Frizzante", "Alpi Marittime", "Glass bottle, fine bubbles, low minerality.", 2.60m, "water", "#8FB8B0", "#F4F0E4", 48, 46, unit: "750 ml");

        // ── Promotional bundles ─────────────────────────────────────────────────
        P(_drinks, "BN-801", "Aperitivo in Terrazza", "Bundle · save €5.40", "Prosecco Col Fondo, grissini, finocchiona and olives.", 32.00m, "giftbox", "#7B3040", "#D9B24C", 6, 40, unit: "set for two", badge: "Bundle");
        P(_pantry, "BN-802", "Cacio e Pepe per Quattro", "Bundle · save €3.10", "Spaghettoni, pecorino romano and Sarawak pepper.", 18.90m, "giftbox", "#8C6A45", "#F1E3C4", 9, 36, unit: "serves 4", badge: "Bundle");
        P(_coffee, "BN-803", "Colazione Italiana", "Bundle · save €1.50", "Two cornetti and two cappuccini, at the bar.", 7.90m, "giftbox", "#5E4735", "#E9C98C", 40, 64, unit: "for two", badge: "Bundle", tax: 0.10m);
        P(_pantry, "BN-804", "Cesto Regalo Bottega", "Bundle · gift hamper", "Oil, pasta, passata, torrone and a bottle of Chianti.", 89.00m, "hamper", "#B98A4E", "#B5532F", 5, 20, unit: "hamper", badge: "Bundle");
        P(_cured, "BN-805", "Tagliere del Salumiere", "Bundle · save €4.00", "A board for two: three salumi, two cheeses, grissini.", 24.00m, "board", "#B98A4E", "#A24A3C", 8, 51, unit: "serves 2", badge: "Bundle");
    }

    private void BuildLoyalty()
    {
        Rewards.Add(new Reward { Id = "espresso", Name = "Caffè Omaggio", Description = "An espresso on the house.", Cost = 150, Kind = RewardKind.AmountOff, Value = 1.40m });
        Rewards.Add(new Reward { Id = "five", Name = "Buono Bottega €5", Description = "Five euro off today's basket.", Cost = 500, Kind = RewardKind.AmountOff, Value = 5.00m });
        Rewards.Add(new Reward { Id = "tasting", Name = "Degustazione Formaggi", Description = "€7.50 towards anything from the cheese counter.", Cost = 700, Kind = RewardKind.AmountOff, Value = 7.50m });
        Rewards.Add(new Reward { Id = "ten", Name = "Buono Bottega €10", Description = "Ten euro off today's basket.", Cost = 900, Kind = RewardKind.AmountOff, Value = 10.00m });
        Rewards.Add(new Reward { Id = "tenpct", Name = "Dieci per Cento", Description = "Ten per cent off the whole basket.", Cost = 1200, Kind = RewardKind.PercentOff, Value = 0.10m });

        Vouchers.Add(new GiftVoucher { Code = "BO-2417-AURORA", Occasion = "Buon compleanno", Balance = 25.00m });
        Vouchers.Add(new GiftVoucher { Code = "BO-5530-GIGLIO", Occasion = "Auguri di nozze", Balance = 50.00m });
        Vouchers.Add(new GiftVoucher { Code = "BO-0098-TIGLIO", Occasion = "Grazie", Balance = 12.50m });
        Vouchers.Add(new GiftVoucher { Code = "BO-7741-ORTO", Occasion = "Buon Natale", Balance = 100.00m });

        var rng = new Random(4711);
        (string Name, string Town, string Since, string Fav, int Points)[] people =
        [
            ("Beatrice Lanfranchi", "Via dei Tigli 14", "2019", "Cheese", 2385),
            ("Ottavio Serragli", "Piazza del Grano 3", "2021", "Charcuterie", 1260),
            ("Ludovica Pratesi", "Vicolo della Fonte 8", "2022", "Bakery", 940),
            ("Amedeo Castronovo", "Corso Garibaldi 121", "2018", "Beverages", 3120),
            ("Fiammetta Roncalli", "Via San Rocco 27", "2023", "Coffee", 415),
            ("Gualtiero Bonfanti", "Salita al Castello 5", "2020", "Pantry", 1785),
            ("Ersilia Mancuso", "Via dell'Orto 40", "2024", "Fresh Produce", 160),
            ("Raniero Dallapiccola", "Largo dei Mercanti 2", "2017", "Charcuterie", 2710),
            ("Clotilde Ferrandi", "Via Nuova 66", "2022", "Cheese", 705),
            ("Ippolito Vasconi", "Borgo Antico 19", "2021", "Beverages", 1090),
            ("Marisol Trevisan", "Via del Molino 11", "2023", "Bakery", 530),
            ("Teodoro Quaglia", "Contrada Olmo 7", "2019", "Pantry", 1440),
            ("Ginevra Altobelli", "Via delle Rose 31", "2024", "Coffee", 85),
            ("Leandro Bertolucci", "Piazza Duomo 9", "2020", "Cheese", 1975)
        ];

        var i = 0;
        foreach (var p in people)
        {
            i++;
            var c = new Customer
            {
                Name = p.Name,
                CardNo = "OLV " + (4200 + i * 137).ToString(CultureInfo.InvariantCulture) + " " + (1000 + i * 613 % 9000).ToString(CultureInfo.InvariantCulture),
                Since = p.Since,
                Favourite = p.Fav,
                Town = p.Town,
                Points = p.Points
            };
            var visits = 4 + rng.Next(5);
            var day = DateTime.Today.AddDays(-1 - rng.Next(4));
            for (var v = 0; v < visits; v++)
            {
                var a = Products[rng.Next(Products.Count)];
                var b = Products[rng.Next(Products.Count)];
                var n = 2 + rng.Next(6);
                c.History.Add(new PastPurchase
                {
                    Date = day,
                    Summary = a.Name + ", " + b.Name + (n > 2 ? $" +{n - 2} more" : ""),
                    Total = Money.Round(12 + (decimal)rng.NextDouble() * 78)
                });
                day = day.AddDays(-3 - rng.Next(16));
            }
            Customers.Add(c);
        }
    }
}
