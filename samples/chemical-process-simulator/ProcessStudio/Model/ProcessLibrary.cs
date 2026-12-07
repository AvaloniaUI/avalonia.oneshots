using System;
using Avalonia.Media;

namespace ProcessStudio.Model;

/// <summary>The four demonstration processes. All names, materials and equipment are fictional.</summary>
public static class ProcessLibrary
{
    public static readonly string[] Keys = { "water", "paint", "emulsion", "food" };

    public static readonly string[] Titles =
    {
        "Water purification", "Speciality paint", "Cosmetic emulsion", "Food-grade liquid",
    };

    public static Flowsheet Create(string key) => key switch
    {
        "paint" => Paint(),
        "emulsion" => Emulsion(),
        "food" => Food(),
        _ => Water(),
    };

    private sealed class B
    {
        private readonly Flowsheet _fs;
        private readonly string _code;
        private int _line = 101;

        public B(Flowsheet fs, string code)
        {
            _fs = fs;
            _code = code;
        }

        public Node Add(EqType t, string tag, string name, int x, int y, string stage, Action<Node>? cfg = null)
        {
            var info = EqCatalog.Get(t);
            var n = new Node
            {
                Id = _fs.NextId++, Type = t, Tag = tag, Name = name, X = x, Y = y, Stage = stage,
                AnnDx = info.Width + 16, AnnDy = -58,
            };
            cfg?.Invoke(n);
            _fs.Nodes.Add(n);
            return n;
        }

        public void Pipe(Node a, string pa, Node b, string pb, string size = "3\"")
        {
            _fs.Pipes.Add(new Pipe
            {
                Id = _fs.NextId++, From = a.Id, FromPort = pa, To = b.Id, ToPort = pb,
                LineNo = $"{size}-{_code}-{_line++}",
            });
        }

        public void Inst(InstKind k, string tag, Node n, int dx, int dy) =>
            _fs.Instruments.Add(new Instrument { Id = _fs.NextId++, Kind = k, Tag = tag, NodeId = n.Id, Dx = dx, Dy = dy });

        public void Script(int hhmm, string action, string target = "")
        {
            var minute = hhmm / 100 * 60 + hhmm % 100;
            _fs.HistoryScript.Add((minute, action, target));
        }
    }

    private static Flowsheet Water()
    {
        var fs = new Flowsheet
        {
            Key = "water", Title = "Water purification", Drawing = "PFD-101",
            Description = "Kestrel Basin works (fictional). River water is coagulated, flocculated, clarified, sand filtered and disinfected before storage. Settled solids and filter backwash go to sludge holding.",
            Accent = Color.Parse("#4CC9D6"),
            Materials = new[]
            {
                new Material { Name = "Treated water", Color = Color.Parse("#4CC9D6"), Light = 0.96 },
                new Material { Name = "Suspended solids", Color = Color.Parse("#A9865A"), Light = 0.02, Solid = 1 },
                new Material { Name = "Coagulant", Color = Color.Parse("#9C8FD0"), Light = 0.1, Solid = 0.7 },
                new Material { Name = "Disinfectant", Color = Color.Parse("#B6E07A"), Light = 0.9 },
            },
        };
        var b = new B(fs, "PW");

        var raw = b.Add(EqType.Feed, "TK-101", "Raw water intake", 100, 300, "Intake", n =>
        {
            n.FeedComp = new[] { 0.86f, 0.14f, 0f, 0f }; n.Feed = 0.62; n.FeedTemp = 11; n.InitialTemp = 11;
            n.Fx = Effect.Particles; n.InitialLevel = 0.55; n.AnnDx = -10; n.AnnDy = -76;
        });
        var p101 = b.Add(EqType.Pump, "P-101", "Raw water pump", 260, 400, "Intake", n => { n.Mixing = 0.7; n.AnnDx = -20; n.AnnDy = 96; });
        var coag = b.Add(EqType.Feed, "TK-102", "Coagulant dosing", 100, 640, "Chemical dosing", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 1f, 0f }; n.Feed = 0.16; n.InitialLevel = 0.7; n.InitialTemp = 15; n.FeedTemp = 15;
            n.AnnDx = -10; n.AnnDy = 160;
        });
        var p102 = b.Add(EqType.Pump, "P-102", "Dosing pump", 260, 720, "Chemical dosing", n => { n.Mixing = 0.35; n.AnnDx = 76; n.AnnDy = 30; });
        var mx201 = b.Add(EqType.Mixer, "MX-201", "Flash mixer", 420, 280, "Coagulation", n =>
        {
            n.Mixing = 0.85; n.Fx = Effect.Vortex; n.InitialLevel = 0.62; n.InitialTemp = 11; n.AnnDx = -14; n.AnnDy = -88;
        });
        var mx202 = b.Add(EqType.Mixer, "MX-202", "Flocculator", 640, 280, "Flocculation", n =>
        {
            n.Mixing = 0.22; n.Fx = Effect.Particles; n.InitialLevel = 0.6; n.InitialTemp = 11; n.AnnDx = 0; n.AnnDy = -88;
        });
        var c301 = b.Add(EqType.Column, "C-301", "Lamella clarifier", 880, 220, "Clarification", n =>
        {
            n.Internals = ColumnInternals.Packing; n.Fx = Effect.Particles; n.InitialLevel = 0.55; n.InitialTemp = 11;
            n.AnnDx = -40; n.AnnDy = 330;
        });
        var f401 = b.Add(EqType.Filter, "F-401", "Rapid sand filter", 1080, 220, "Filtration", n =>
        {
            n.Fx = Effect.Particles; n.InitialLevel = 0.6; n.InitialTemp = 11; n.AnnDx = -20; n.AnnDy = -88;
        });
        var v401 = b.Add(EqType.Valve, "V-401", "Filtrate control valve", 1240, 330, "Filtration", n => { n.Opening = 0.85; n.AnnDx = -30; n.AnnDy = 48; });
        var r501 = b.Add(EqType.Reactor, "R-501", "UV and chlorine contactor", 1360, 260, "Disinfection", n =>
        {
            n.Mixing = 0.4; n.Heating = 0.05; n.Fx = Effect.Bubbles; n.InitialLevel = 0.58; n.InitialTemp = 12;
            n.AnnDx = -30; n.AnnDy = 226;
        });
        var p501 = b.Add(EqType.Pump, "P-501", "Transfer pump", 1580, 400, "Storage", n => { n.Mixing = 0.75; n.AnnDx = -40; n.AnnDy = 96; });
        var tk701 = b.Add(EqType.Storage, "TK-701", "Treated water reservoir", 1740, 260, "Storage", n =>
        {
            n.InitialLevel = 0.46; n.InitialTemp = 12; n.AnnDx = -10; n.AnnDy = -80;
        });
        var dis = b.Add(EqType.Feed, "TK-103", "Disinfectant dosing", 1300, 700, "Chemical dosing", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 0f, 1f }; n.Feed = 0.12; n.InitialLevel = 0.65; n.InitialTemp = 14; n.FeedTemp = 14;
            n.AnnDx = 116; n.AnnDy = 150;
        });
        var p103 = b.Add(EqType.Pump, "P-103", "Dosing pump", 1460, 800, "Chemical dosing", n => { n.Mixing = 0.3; n.AnnDx = 76; n.AnnDy = 10; });
        var p301 = b.Add(EqType.Pump, "P-301", "Sludge pump", 980, 600, "Sludge", n => { n.Mixing = 0.5; n.AnnDx = -150; n.AnnDy = 20; });
        var tk602 = b.Add(EqType.Storage, "TK-602", "Sludge holding", 1060, 780, "Sludge", n =>
        {
            n.InitialLevel = 0.3; n.Fx = Effect.Particles; n.InitialTemp = 11; n.AnnDx = -190; n.AnnDy = 40;
        });

        b.Pipe(raw, "N2", p101, "N1", "6\"");
        b.Pipe(p101, "N2", mx201, "N1", "6\"");
        b.Pipe(coag, "N2", p102, "N1", "1\"");
        b.Pipe(p102, "N2", mx201, "N3", "1\"");
        b.Pipe(mx201, "N2", mx202, "N1", "6\"");
        b.Pipe(mx202, "N2", c301, "N1", "6\"");
        b.Pipe(c301, "N2", f401, "N1", "6\"");
        b.Pipe(c301, "N3", p301, "N1", "3\"");
        b.Pipe(p301, "N2", tk602, "N1", "3\"");
        b.Pipe(f401, "N2", v401, "N1", "6\"");
        b.Pipe(f401, "N3", tk602, "N3", "3\"");
        b.Pipe(v401, "N2", r501, "N1", "6\"");
        b.Pipe(dis, "N2", p103, "N1", "1\"");
        b.Pipe(p103, "N2", r501, "N4", "1\"");
        b.Pipe(r501, "N2", p501, "N1", "6\"");
        b.Pipe(p501, "N2", tk701, "N1", "6\"");

        b.Inst(InstKind.LT, "LT-101", raw, -36, 70);
        b.Inst(InstKind.FT, "FT-101", p101, 30, -40);
        b.Inst(InstKind.TT, "TT-201", mx201, 150, 76);
        b.Inst(InstKind.LT, "LT-202", mx202, 150, 76);
        b.Inst(InstKind.LT, "LT-301", c301, 116, 170);
        b.Inst(InstKind.PT, "PT-401", f401, 110, 60);
        b.Inst(InstKind.TT, "TT-501", r501, 176, 90);
        b.Inst(InstKind.PT, "PT-501", r501, 176, 140);
        b.Inst(InstKind.FT, "FT-501", p501, 30, -40);
        b.Inst(InstKind.LT, "LT-701", tk701, 70, 214);
        b.Inst(InstKind.LT, "LT-602", tk602, 176, 90);

        b.Script(0640, "feed", "TK-101:0.92");
        b.Script(0712, "feed", "TK-101:0.62");
        b.Script(0735, "stop", "P-301");
        b.Script(0752, "start", "P-301");
        b.Script(0818, "lose", "TT-501");
        b.Script(0829, "restore", "TT-501");
        b.Script(0841, "mix", "MX-202:0.32");
        return fs;
    }

    private static Flowsheet Paint()
    {
        var fs = new Flowsheet
        {
            Key = "paint", Title = "Speciality paint", Drawing = "PFD-202",
            Description = "Atelier coatings line (fictional). Pigment slurries and tint pastes are dispersed under high shear, let down with binder and solvent, cooled, strained and stored. Strainer rejects pass through a solvent recovery column.",
            Accent = Color.Parse("#9C8FD0"),
            Materials = new[]
            {
                new Material { Name = "Titanium white slurry", Color = Color.Parse("#ECE6D6"), Light = 0.05, Solid = 0.35 },
                new Material { Name = "Ultramarine tint paste", Color = Color.Parse("#4D5FE0"), Light = 0.04, Solid = 0.45 },
                new Material { Name = "Oxide red tint paste", Color = Color.Parse("#C0563F"), Light = 0.04, Solid = 0.45 },
                new Material { Name = "Alkyd resin binder", Color = Color.Parse("#D9A84B"), Light = 0.08 },
                new Material { Name = "Mineral solvent", Color = Color.Parse("#A8E6EE"), Light = 0.95 },
            },
        };
        var b = new B(fs, "PT");

        var white = b.Add(EqType.Feed, "TK-110", "Titanium white slurry", 80, 120, "Raw materials", n =>
        {
            n.FeedComp = new[] { 1f, 0f, 0f, 0f, 0f }; n.Feed = 0.55; n.InitialLevel = 0.62; n.InitialTemp = 19; n.FeedTemp = 19;
            n.Fx = Effect.Particles; n.AnnDx = -10; n.AnnDy = -74;
        });
        var blue = b.Add(EqType.Feed, "TK-120", "Ultramarine tint paste", 80, 330, "Raw materials", n =>
        {
            n.FeedComp = new[] { 0f, 1f, 0f, 0f, 0f }; n.Feed = 0.2; n.InitialLevel = 0.7; n.InitialTemp = 19; n.FeedTemp = 19;
            n.AnnDx = 116; n.AnnDy = -6;
        });
        var red = b.Add(EqType.Feed, "TK-130", "Oxide red tint paste", 80, 540, "Raw materials", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 1f, 0f, 0f }; n.Feed = 0.12; n.InitialLevel = 0.66; n.InitialTemp = 19; n.FeedTemp = 19;
            n.AnnDx = 116; n.AnnDy = -6;
        });
        var resin = b.Add(EqType.Feed, "TK-140", "Alkyd resin binder", 80, 750, "Raw materials", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 0f, 1f, 0f }; n.Feed = 0.42; n.InitialLevel = 0.58; n.InitialTemp = 32; n.FeedTemp = 34;
            n.AnnDx = 116; n.AnnDy = 70;
        });
        var solvent = b.Add(EqType.Feed, "TK-150", "Mineral solvent", 80, 960, "Raw materials", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 0f, 0f, 1f }; n.Feed = 0.3; n.InitialLevel = 0.5; n.InitialTemp = 17; n.FeedTemp = 17;
            n.AnnDx = 116; n.AnnDy = 70;
        });
        var p140 = b.Add(EqType.Pump, "P-140", "Binder pump", 260, 840, "Raw materials", n => { n.Mixing = 0.6; n.AnnDx = 76; n.AnnDy = 40; });
        var mx210 = b.Add(EqType.Mixer, "MX-210", "High-shear disperser", 420, 240, "Dispersion", n =>
        {
            n.Mixing = 0.88; n.Fx = Effect.Vortex; n.InitialLevel = 0.6; n.InitialTemp = 26; n.AnnDx = 136; n.AnnDy = -50;
        });
        var r220 = b.Add(EqType.Reactor, "R-220", "Let-down vessel", 700, 380, "Let-down", n =>
        {
            n.Mixing = 0.45; n.Heating = 0.3; n.Fx = Effect.Vortex; n.InitialLevel = 0.55; n.InitialTemp = 38; n.AnnDx = 156; n.AnnDy = -50;
        });
        var p230 = b.Add(EqType.Pump, "P-230", "Product pump", 900, 560, "Conditioning", n => { n.Mixing = 0.7; n.AnnDx = -30; n.AnnDy = 96; });
        var e240 = b.Add(EqType.Exchanger, "E-240", "Product cooler", 1040, 560, "Conditioning", n =>
        {
            n.Setpoint = 24; n.Heating = 0.75; n.AnnDx = 20; n.AnnDy = 96;
        });
        var f250 = b.Add(EqType.Filter, "F-250", "Bag strainer", 1300, 440, "Straining", n =>
        {
            n.Fx = Effect.Particles; n.InitialLevel = 0.6; n.InitialTemp = 26; n.AnnDx = -40; n.AnnDy = -90;
        });
        var tk260 = b.Add(EqType.Storage, "TK-260", "Finished coating", 1480, 380, "Storage", n =>
        {
            n.InitialLevel = 0.42; n.InitialTemp = 25; n.Mixing = 0.2; n.AnnDx = 156; n.AnnDy = 0;
        });
        var c270 = b.Add(EqType.Column, "C-270", "Solvent recovery column", 1380, 720, "Solvent recovery", n =>
        {
            n.Heating = 0.65; n.Fx = Effect.Bubbles; n.InitialLevel = 0.45; n.InitialTemp = 70; n.AnnDx = -200; n.AnnDy = 120;
        });
        var tk280 = b.Add(EqType.Storage, "TK-280", "Recovered solvent", 1600, 680, "Solvent recovery", n =>
        {
            n.InitialLevel = 0.35; n.InitialTemp = 30; n.AnnDx = 156; n.AnnDy = 10;
        });
        var tk290 = b.Add(EqType.Storage, "TK-290", "Residue drum store", 1600, 920, "Solvent recovery", n =>
        {
            n.InitialLevel = 0.25; n.InitialTemp = 35; n.Fx = Effect.Particles; n.AnnDx = 156; n.AnnDy = 20;
        });

        b.Pipe(white, "N2", mx210, "N1");
        b.Pipe(blue, "N2", mx210, "N3", "2\"");
        b.Pipe(red, "N2", mx210, "N4", "2\"");
        b.Pipe(resin, "N2", p140, "N1");
        b.Pipe(p140, "N2", r220, "N3");
        b.Pipe(solvent, "N2", r220, "N4", "2\"");
        b.Pipe(mx210, "N2", r220, "N1", "4\"");
        b.Pipe(r220, "N2", p230, "N1", "4\"");
        b.Pipe(p230, "N2", e240, "N1", "4\"");
        b.Pipe(e240, "N2", f250, "N1", "4\"");
        b.Pipe(f250, "N2", tk260, "N1", "4\"");
        b.Pipe(f250, "N3", c270, "N1", "2\"");
        b.Pipe(c270, "N2", tk280, "N1", "2\"");
        b.Pipe(c270, "N3", tk290, "N1", "2\"");

        b.Inst(InstKind.LT, "LT-110", white, -36, 70);
        b.Inst(InstKind.TT, "TT-210", mx210, 150, 90);
        b.Inst(InstKind.LT, "LT-220", r220, 176, 80);
        b.Inst(InstKind.TT, "TT-220", r220, 176, 130);
        b.Inst(InstKind.PT, "PT-230", p230, 30, -40);
        b.Inst(InstKind.FT, "FT-230", p230, 96, -40);
        b.Inst(InstKind.TT, "TT-240", e240, 200, -30);
        b.Inst(InstKind.PT, "PT-250", f250, 110, 30);
        b.Inst(InstKind.LT, "LT-260", tk260, 70, 214);
        b.Inst(InstKind.TT, "TT-270", c270, 116, 120);

        b.Script(0650, "mix", "MX-210:0.96");
        b.Script(0722, "feed", "TK-120:0.32");
        b.Script(0748, "heat", "R-220:0.48");
        b.Script(0805, "lose", "PT-250");
        b.Script(0814, "restore", "PT-250");
        b.Script(0830, "feed", "TK-120:0.2");
        return fs;
    }

    private static Flowsheet Emulsion()
    {
        var fs = new Flowsheet
        {
            Key = "emulsion", Title = "Cosmetic emulsion", Drawing = "PFD-303",
            Description = "Lumen cream line (fictional). A heated water phase and a melted oil and wax phase are homogenised into an emulsion, cooled, deaerated under vacuum, finished with fragrance and actives, polished and held.",
            Accent = Color.Parse("#E58FB8"),
            Materials = new[]
            {
                new Material { Name = "Purified water phase", Color = Color.Parse("#7FD8E6"), Light = 0.06 },
                new Material { Name = "Botanical oil phase", Color = Color.Parse("#E2C15A"), Light = 0.04 },
                new Material { Name = "Emulsifier wax", Color = Color.Parse("#F2EBD9"), Light = 0.02, Solid = 0.25 },
                new Material { Name = "Fragrance accord", Color = Color.Parse("#E58FB8"), Light = 0.55 },
                new Material { Name = "Active serum", Color = Color.Parse("#A38FE0"), Light = 0.1 },
                new Material { Name = "Entrained air", Color = Color.Parse("#DCE6F2"), Light = 0.99 },
            },
        };
        var b = new B(fs, "CE");

        var water = b.Add(EqType.Feed, "TK-310", "Purified water phase", 100, 140, "Water phase", n =>
        {
            n.FeedComp = new[] { 0.97f, 0f, 0f, 0f, 0f, 0.03f }; n.Feed = 0.6; n.InitialLevel = 0.6; n.InitialTemp = 18; n.FeedTemp = 18;
            n.AnnDx = -10; n.AnnDy = -74;
        });
        var e311 = b.Add(EqType.Exchanger, "E-311", "Water phase heater", 260, 260, "Water phase", n =>
        {
            n.Setpoint = 76; n.Heating = 0.8; n.AnnDx = 10; n.AnnDy = -76;
        });
        var oil = b.Add(EqType.Feed, "TK-320", "Botanical oil phase", 100, 440, "Oil phase", n =>
        {
            n.FeedComp = new[] { 0f, 0.97f, 0f, 0f, 0f, 0.03f }; n.Feed = 0.34; n.InitialLevel = 0.55; n.InitialTemp = 24; n.FeedTemp = 24;
            n.AnnDx = -10; n.AnnDy = 156;
        });
        var wax = b.Add(EqType.Feed, "TK-330", "Emulsifier wax", 100, 760, "Oil phase", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 1f, 0f, 0f, 0f }; n.Feed = 0.12; n.InitialLevel = 0.5; n.InitialTemp = 45; n.FeedTemp = 48;
            n.Fx = Effect.Particles; n.AnnDx = -10; n.AnnDy = 156;
        });
        var mx321 = b.Add(EqType.Mixer, "MX-321", "Oil and wax melt vessel", 320, 460, "Oil phase", n =>
        {
            n.Mixing = 0.45; n.Heating = 0.78; n.Fx = Effect.Bubbles; n.InitialLevel = 0.55; n.InitialTemp = 72;
            n.AnnDx = 136; n.AnnDy = 170;
        });
        var r340 = b.Add(EqType.Reactor, "R-340", "Homogeniser reactor", 600, 300, "Emulsification", n =>
        {
            n.Mixing = 0.92; n.Heating = 0.55; n.Fx = Effect.Droplets; n.InitialLevel = 0.6; n.InitialTemp = 74;
            n.AnnDx = 40; n.AnnDy = -100;
        });
        var p341 = b.Add(EqType.Pump, "P-341", "Emulsion pump", 800, 440, "Cooling", n => { n.Mixing = 0.6; n.AnnDx = -20; n.AnnDy = 96; });
        var e350 = b.Add(EqType.Exchanger, "E-350", "Cool-down exchanger", 940, 430, "Cooling", n =>
        {
            n.Setpoint = 32; n.Heating = 0.8; n.AnnDx = 10; n.AnnDy = 96;
        });
        var c360 = b.Add(EqType.Column, "C-360", "Vacuum deaerator", 1200, 300, "Deaeration", n =>
        {
            n.Internals = ColumnInternals.Packing; n.Fx = Effect.Bubbles; n.InitialLevel = 0.5; n.InitialTemp = 33; n.Heating = 0.1;
            n.AnnDx = -190; n.AnnDy = 320;
        });
        var tk365 = b.Add(EqType.Storage, "TK-365", "Vapour condensate", 1360, 40, "Deaeration", n =>
        {
            n.InitialLevel = 0.25; n.InitialTemp = 22; n.AnnDx = 156; n.AnnDy = 10;
        });
        var frag = b.Add(EqType.Feed, "TK-380", "Fragrance accord", 1560, 170, "Finishing", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 0f, 1f, 0f, 0f }; n.Feed = 0.06; n.InitialLevel = 0.6; n.InitialTemp = 20; n.FeedTemp = 20;
            n.AnnDx = 116; n.AnnDy = -6;
        });
        var serum = b.Add(EqType.Feed, "TK-390", "Active serum", 1740, 170, "Finishing", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 0f, 0f, 1f, 0f }; n.Feed = 0.08; n.InitialLevel = 0.55; n.InitialTemp = 8; n.FeedTemp = 8;
            n.AnnDx = 116; n.AnnDy = -6;
        });
        var mx370 = b.Add(EqType.Mixer, "MX-370", "Cool-down finishing vessel", 1400, 420, "Finishing", n =>
        {
            n.Mixing = 0.4; n.Fx = Effect.Droplets; n.InitialLevel = 0.5; n.InitialTemp = 30; n.AnnDx = -30; n.AnnDy = 210;
        });
        var f375 = b.Add(EqType.Filter, "F-375", "Cartridge polish filter", 1600, 480, "Holding", n =>
        {
            n.InitialLevel = 0.6; n.InitialTemp = 29; n.AnnDx = -30; n.AnnDy = 176;
        });
        var tk395 = b.Add(EqType.Storage, "TK-395", "Bulk cream holding", 1760, 460, "Holding", n =>
        {
            n.InitialLevel = 0.44; n.InitialTemp = 28; n.Mixing = 0.15; n.AnnDx = -40; n.AnnDy = 220;
        });

        b.Pipe(water, "N2", e311, "N1");
        b.Pipe(e311, "N2", r340, "N1");
        b.Pipe(oil, "N2", mx321, "N1");
        b.Pipe(wax, "N2", mx321, "N3", "2\"");
        b.Pipe(mx321, "N2", r340, "N3");
        b.Pipe(r340, "N2", p341, "N1");
        b.Pipe(p341, "N2", e350, "N1");
        b.Pipe(e350, "N2", c360, "N1");
        b.Pipe(c360, "N2", tk365, "N1", "2\"");
        b.Pipe(c360, "N3", mx370, "N1");
        b.Pipe(frag, "N2", mx370, "N3", "1\"");
        b.Pipe(serum, "N2", mx370, "N4", "1\"");
        b.Pipe(mx370, "N2", f375, "N1");
        b.Pipe(f375, "N2", tk395, "N1");

        b.Inst(InstKind.TT, "TT-311", e311, 196, -30);
        b.Inst(InstKind.TT, "TT-321", mx321, -36, 100);
        b.Inst(InstKind.TT, "TT-340", r340, 176, 80);
        b.Inst(InstKind.PT, "PT-340", r340, 176, 130);
        b.Inst(InstKind.LT, "LT-340", r340, -36, 130);
        b.Inst(InstKind.FT, "FT-341", p341, 30, -40);
        b.Inst(InstKind.TT, "TT-350", e350, 196, -30);
        b.Inst(InstKind.PT, "PT-360", c360, -36, 60);
        b.Inst(InstKind.LT, "LT-370", mx370, -36, 100);
        b.Inst(InstKind.LT, "LT-395", tk395, 176, 90);

        b.Script(0645, "heat", "R-340:0.7");
        b.Script(0715, "heat", "R-340:0.55");
        b.Script(0730, "lose", "TT-340");
        b.Script(0741, "restore", "TT-340");
        b.Script(0802, "stop", "P-341");
        b.Script(0812, "start", "P-341");
        return fs;
    }

    private static Flowsheet Food()
    {
        var fs = new Flowsheet
        {
            Key = "food", Title = "Food-grade liquid", Drawing = "PFD-404",
            Description = "Orchard nectar line (fictional). Water, cane syrup and fruit concentrate are blended, pasteurised, held, cooled, stripped of aroma for recovery, polished and stored aseptically.",
            Accent = Color.Parse("#E0873E"),
            Materials = new[]
            {
                new Material { Name = "Potable water", Color = Color.Parse("#6FD2DF"), Light = 0.03 },
                new Material { Name = "Cane syrup", Color = Color.Parse("#D9A441"), Light = 0.01 },
                new Material { Name = "Fruit concentrate", Color = Color.Parse("#E0673E"), Light = 0.02, Solid = 0.18 },
                new Material { Name = "Natural aroma", Color = Color.Parse("#F3D98A"), Light = 0.85 },
                new Material { Name = "Dissolved air", Color = Color.Parse("#DDE7F0"), Light = 0.99 },
            },
        };
        var b = new B(fs, "FL");

        var water = b.Add(EqType.Feed, "TK-410", "Potable water", 80, 140, "Ingredients", n =>
        {
            n.FeedComp = new[] { 0.98f, 0f, 0f, 0f, 0.02f }; n.Feed = 0.55; n.InitialLevel = 0.6; n.InitialTemp = 12; n.FeedTemp = 12;
            n.AnnDx = -10; n.AnnDy = -74;
        });
        var syrup = b.Add(EqType.Feed, "TK-420", "Cane syrup", 80, 380, "Ingredients", n =>
        {
            n.FeedComp = new[] { 0f, 1f, 0f, 0f, 0f }; n.Feed = 0.26; n.InitialLevel = 0.62; n.InitialTemp = 30; n.FeedTemp = 32;
            n.AnnDx = 116; n.AnnDy = 70;
        });
        var conc = b.Add(EqType.Feed, "TK-430", "Fruit concentrate", 80, 620, "Ingredients", n =>
        {
            n.FeedComp = new[] { 0f, 0f, 0.92f, 0.06f, 0.02f }; n.Feed = 0.3; n.InitialLevel = 0.58; n.InitialTemp = 4; n.FeedTemp = 4;
            n.Fx = Effect.Particles; n.AnnDx = 116; n.AnnDy = 70;
        });
        var mx440 = b.Add(EqType.Mixer, "MX-440", "Blend tank", 360, 300, "Blending", n =>
        {
            n.Mixing = 0.6; n.Fx = Effect.Vortex; n.InitialLevel = 0.56; n.InitialTemp = 13; n.AnnDx = 0; n.AnnDy = -100;
        });
        var p441 = b.Add(EqType.Pump, "P-441", "Feed pump", 540, 420, "Pasteurisation", n => { n.Mixing = 0.7; n.AnnDx = -40; n.AnnDy = 96; });
        var v445 = b.Add(EqType.Valve, "V-445", "Flow control valve", 630, 430, "Pasteurisation", n => { n.Opening = 0.9; n.AnnDx = -14; n.AnnDy = -70; });
        var e450 = b.Add(EqType.Exchanger, "E-450", "Pasteuriser heating section", 720, 410, "Pasteurisation", n =>
        {
            n.Setpoint = 86; n.Heating = 0.85; n.AnnDx = 10; n.AnnDy = 96;
        });
        var r455 = b.Add(EqType.Reactor, "R-455", "Holding cell", 980, 340, "Pasteurisation", n =>
        {
            n.Mixing = 0.18; n.Heating = 0.45; n.Fx = Effect.Plain; n.InitialLevel = 0.55; n.InitialTemp = 84; n.AnnDx = 10; n.AnnDy = -100;
        });
        var e460 = b.Add(EqType.Exchanger, "E-460", "Regenerative cooler", 1200, 490, "Cooling", n =>
        {
            n.Setpoint = 6; n.Heating = 0.8; n.AnnDx = 10; n.AnnDy = 96;
        });
        var c470 = b.Add(EqType.Column, "C-470", "Aroma recovery stripper", 1460, 300, "Aroma recovery", n =>
        {
            n.Fx = Effect.Bubbles; n.Heating = 0.15; n.InitialLevel = 0.5; n.InitialTemp = 9; n.AnnDx = -190; n.AnnDy = -20;
        });
        var tk475 = b.Add(EqType.Storage, "TK-475", "Aroma essence", 1640, 60, "Aroma recovery", n =>
        {
            n.InitialLevel = 0.3; n.InitialTemp = 6; n.AnnDx = 156; n.AnnDy = 10;
        });
        var f480 = b.Add(EqType.Filter, "F-480", "Polishing filter", 1620, 520, "Polishing", n =>
        {
            n.InitialLevel = 0.6; n.InitialTemp = 8; n.Fx = Effect.Particles; n.AnnDx = -40; n.AnnDy = 176;
        });
        var tk490 = b.Add(EqType.Storage, "TK-490", "Aseptic product tank", 1780, 560, "Aseptic storage", n =>
        {
            n.InitialLevel = 0.42; n.InitialTemp = 7; n.Mixing = 0.15; n.AnnDx = -30; n.AnnDy = 220;
        });

        b.Pipe(water, "N2", mx440, "N1", "4\"");
        b.Pipe(syrup, "N2", mx440, "N3", "2\"");
        b.Pipe(conc, "N2", mx440, "N4", "2\"");
        b.Pipe(mx440, "N2", p441, "N1", "4\"");
        b.Pipe(p441, "N2", v445, "N1", "4\"");
        b.Pipe(v445, "N2", e450, "N1", "4\"");
        b.Pipe(e450, "N2", r455, "N1", "4\"");
        b.Pipe(r455, "N2", e460, "N1", "4\"");
        b.Pipe(e460, "N2", c470, "N1", "4\"");
        b.Pipe(c470, "N2", tk475, "N1", "1\"");
        b.Pipe(c470, "N3", f480, "N1", "4\"");
        b.Pipe(f480, "N2", tk490, "N1", "4\"");

        b.Inst(InstKind.LT, "LT-440", mx440, -36, 90);
        b.Inst(InstKind.FT, "FT-441", p441, 30, -40);
        b.Inst(InstKind.PT, "PT-441", p441, 30, 100);
        b.Inst(InstKind.TT, "TT-450", e450, 196, -30);
        b.Inst(InstKind.TT, "TT-455", r455, 176, 80);
        b.Inst(InstKind.TT, "TT-460", e460, 196, -30);
        b.Inst(InstKind.PT, "PT-470", c470, 116, 120);
        b.Inst(InstKind.LT, "LT-470", c470, 116, 220);
        b.Inst(InstKind.LT, "LT-490", tk490, 176, 90);

        b.Script(0655, "heat", "E-450:0.6");
        b.Script(0708, "heat", "E-450:0.85");
        b.Script(0740, "feed", "TK-430:0.44");
        b.Script(0758, "lose", "TT-455");
        b.Script(0806, "restore", "TT-455");
        b.Script(0825, "feed", "TK-430:0.3");
        return fs;
    }
}
