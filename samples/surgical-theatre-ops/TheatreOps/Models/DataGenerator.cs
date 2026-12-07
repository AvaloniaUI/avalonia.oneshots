using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;

namespace TheatreOps.Models;

/// <summary>
/// Builds the fictional hospital: theatres, staff, equipment, today's list and four weeks of history.
/// Everything is generated locally from fixed seeds, so every run of a scenario is identical.
/// </summary>
public static class DataGenerator
{
    private sealed record CatalogueEntry(string Name, int Min, int Max, EquipmentKind[] Kinds, int Prep = 20);

    private static readonly (string Code, string Name, string Hex)[] SpecialityDefs =
    {
        ("ORT", "Orthopaedics", "#2B57D9"),
        ("CTH", "Cardiothoracic", "#C73550"),
        ("NEU", "Neurosurgery", "#6B48C8"),
        ("GEN", "General surgery", "#16877A"),
        ("VAS", "Vascular", "#A93A8E"),
        ("URO", "Urology", "#C98418"),
        ("GYN", "Gynaecology", "#D9577C"),
        ("ENT", "Ear, nose & throat", "#2F95C2"),
        ("PLA", "Plastics", "#8A6638"),
        ("OPH", "Ophthalmology", "#4A9637"),
        ("CRS", "Colorectal", "#5E7A1E"),
    };

    private static readonly Dictionary<string, CatalogueEntry[]> Catalogue = new()
    {
        ["ORT"] = new CatalogueEntry[]
        {
            new("Total hip replacement", 90, 130, new[] { EquipmentKind.Electrosurgical }),
            new("Total knee replacement", 85, 120, new[] { EquipmentKind.Electrosurgical }),
            new("Arthroscopic ACL reconstruction", 70, 100, new[] { EquipmentKind.EndoscopyTower }),
            new("Hip fracture fixation", 60, 90, new[] { EquipmentKind.CArm, EquipmentKind.OperatingTable }),
            new("Shoulder arthroscopy", 50, 80, new[] { EquipmentKind.EndoscopyTower }),
            new("Carpal tunnel release", 20, 35, Array.Empty<EquipmentKind>(), 15),
            new("Spinal fusion L4–L5", 150, 210, new[] { EquipmentKind.CArm, EquipmentKind.Navigation, EquipmentKind.OperatingTable }, 30),
        },
        ["CTH"] = new CatalogueEntry[]
        {
            new("Coronary artery bypass graft", 200, 260, new[] { EquipmentKind.HeartLung, EquipmentKind.Anaesthesia, EquipmentKind.Electrosurgical }, 40),
            new("Aortic valve replacement", 170, 230, new[] { EquipmentKind.HeartLung, EquipmentKind.Ultrasound }, 40),
            new("VATS lobectomy", 110, 160, new[] { EquipmentKind.EndoscopyTower, EquipmentKind.Electrosurgical }, 30),
        },
        ["NEU"] = new CatalogueEntry[]
        {
            new("Craniotomy for tumour resection", 170, 240, new[] { EquipmentKind.Microscope, EquipmentKind.Navigation, EquipmentKind.Anaesthesia }, 40),
            new("Lumbar microdiscectomy", 60, 95, new[] { EquipmentKind.Microscope, EquipmentKind.CArm }, 25),
            new("Ventriculoperitoneal shunt", 55, 85, new[] { EquipmentKind.Navigation }, 25),
            new("Anterior cervical discectomy", 90, 130, new[] { EquipmentKind.Microscope, EquipmentKind.CArm }, 25),
        },
        ["GEN"] = new CatalogueEntry[]
        {
            new("Laparoscopic cholecystectomy", 50, 85, new[] { EquipmentKind.EndoscopyTower, EquipmentKind.Electrosurgical }),
            new("Inguinal hernia repair", 40, 65, new[] { EquipmentKind.Electrosurgical }, 15),
            new("Laparoscopic appendicectomy", 40, 65, new[] { EquipmentKind.EndoscopyTower }),
            new("Thyroidectomy", 90, 130, new[] { EquipmentKind.Electrosurgical }),
            new("Robotic fundoplication", 100, 140, new[] { EquipmentKind.Robot }, 30),
        },
        ["VAS"] = new CatalogueEntry[]
        {
            new("Endovascular aneurysm repair", 120, 170, new[] { EquipmentKind.CArm, EquipmentKind.Ultrasound }, 30),
            new("Carotid endarterectomy", 90, 130, new[] { EquipmentKind.Ultrasound, EquipmentKind.Electrosurgical }, 25),
            new("Femoral–popliteal bypass", 140, 190, new[] { EquipmentKind.CArm }, 25),
            new("Endovenous laser ablation", 35, 60, new[] { EquipmentKind.Ultrasound, EquipmentKind.Laser }, 15),
        },
        ["URO"] = new CatalogueEntry[]
        {
            new("Robotic prostatectomy", 150, 200, new[] { EquipmentKind.Robot }, 30),
            new("Transurethral resection of prostate", 45, 75, new[] { EquipmentKind.EndoscopyTower }, 15),
            new("Ureteroscopy & laser lithotripsy", 40, 75, new[] { EquipmentKind.Laser, EquipmentKind.CArm }, 15),
            new("Laparoscopic nephrectomy", 130, 180, new[] { EquipmentKind.EndoscopyTower, EquipmentKind.Electrosurgical }, 25),
        },
        ["GYN"] = new CatalogueEntry[]
        {
            new("Laparoscopic hysterectomy", 100, 150, new[] { EquipmentKind.EndoscopyTower, EquipmentKind.Electrosurgical }),
            new("Operative hysteroscopy", 25, 45, new[] { EquipmentKind.EndoscopyTower }, 15),
            new("Laparoscopic ovarian cystectomy", 60, 95, new[] { EquipmentKind.EndoscopyTower }),
            new("Robotic myomectomy", 130, 180, new[] { EquipmentKind.Robot }, 30),
        },
        ["ENT"] = new CatalogueEntry[]
        {
            new("Endoscopic sinus surgery", 60, 95, new[] { EquipmentKind.EndoscopyTower, EquipmentKind.Navigation }),
            new("Tonsillectomy", 30, 50, new[] { EquipmentKind.Electrosurgical }, 15),
            new("Tympanoplasty", 80, 115, new[] { EquipmentKind.Microscope }),
            new("Septoplasty", 45, 70, Array.Empty<EquipmentKind>(), 15),
        },
        ["PLA"] = new CatalogueEntry[]
        {
            new("Free flap breast reconstruction", 230, 300, new[] { EquipmentKind.Microscope, EquipmentKind.Ultrasound, EquipmentKind.SurgicalLight }, 35),
            new("Split-thickness skin graft", 45, 75, new[] { EquipmentKind.Electrosurgical, EquipmentKind.SurgicalLight }, 15),
            new("Flexor tendon repair", 60, 90, Array.Empty<EquipmentKind>(), 15),
            new("Abdominoplasty", 120, 160, new[] { EquipmentKind.Electrosurgical }),
        },
        ["OPH"] = new CatalogueEntry[]
        {
            new("Phacoemulsification cataract", 20, 35, new[] { EquipmentKind.Microscope }, 10),
            new("Pars plana vitrectomy", 60, 95, new[] { EquipmentKind.Microscope, EquipmentKind.Laser }, 15),
            new("Trabeculectomy", 45, 70, new[] { EquipmentKind.Microscope }, 15),
            new("Corneal transplant", 70, 105, new[] { EquipmentKind.Microscope }, 15),
        },
        ["CRS"] = new CatalogueEntry[]
        {
            new("Laparoscopic right hemicolectomy", 140, 190, new[] { EquipmentKind.EndoscopyTower, EquipmentKind.Electrosurgical }, 30),
            new("Robotic anterior resection", 170, 230, new[] { EquipmentKind.Robot }, 30),
            new("Haemorrhoidectomy", 25, 45, new[] { EquipmentKind.Electrosurgical }, 15),
            new("Ileostomy reversal", 85, 125, new[] { EquipmentKind.Electrosurgical }),
        },
    };

    private static readonly string[] TheatreSpecs = { "ORT", "ORT", "CTH", "NEU", "GEN", "VAS", "URO", "GYN", "ENT", "PLA", "OPH", "CRS" };

    private static readonly (string Name, string Spec)[] Surgeons =
    {
        ("Mr Tomasz Wierzbicki", "ORT"), ("Ms Adaeze Nwosu", "ORT"), ("Mr Callum Reid", "ORT"), ("Ms Priya Raman", "ORT"),
        ("Mr Henrik Solberg", "CTH"), ("Ms Leila Haddad", "CTH"),
        ("Ms Ingrid Falk", "NEU"), ("Mr Arjun Mehta", "NEU"),
        ("Ms Clara Benedetti", "GEN"), ("Mr Samuel Osei", "GEN"), ("Ms Hana Kobayashi", "GEN"),
        ("Mr Matteo Ricci", "VAS"), ("Ms Ruth Abernethy", "VAS"),
        ("Mr Kwame Asante", "URO"), ("Ms Elena Sokolova", "URO"),
        ("Ms Fiona Gallagher", "GYN"), ("Ms Yasmin Darwish", "GYN"),
        ("Mr Oliver Brandt", "ENT"), ("Ms Mei Lin Tan", "ENT"),
        ("Ms Sofia Lindqvist", "PLA"), ("Mr Rafael Moreno", "PLA"),
        ("Ms Aoife Brennan", "OPH"), ("Mr Daniel Okoro", "OPH"),
        ("Mr Lukas Hoffmann", "CRS"), ("Ms Nadia Rahman", "CRS"),
    };

    private static readonly string[] Anaesthetists =
    {
        "Dr Margaret Ellison", "Dr Tariq Saleem", "Dr Joanna Kowalczyk", "Dr Benedict Hale", "Dr Amara Diallo", "Dr Felix Navarro", "Dr Grace Whitfield",
        "Dr Ravi Chandran", "Dr Lucia Ferreira", "Dr Owen Prichard", "Dr Sakura Mori", "Dr Isaac Mensah", "Dr Helena Vos", "Dr Patrick Doyle"
    };

    private static readonly string[] ScrubNurses =
    {
        "Beatriz Alves", "Connor Walsh", "Divya Nair", "Emeka Obi", "Freya Holm", "Gabriel Dumont", "Harriet Lowe",
        "Imani Clarke", "Jonas Eriksen", "Katarzyna Nowak", "Liam Fraser", "Maya Sato", "Nikolai Petrov", "Olivia Grant"
    };

    private static readonly string[] Circulating =
    {
        "Pedro Santos", "Quinn Harper", "Rosa Martinez", "Sanjay Patel", "Thea Morgan", "Umar Farooq", "Vera Lindgren",
        "Wesley Adams", "Ximena Castro", "Yusuf Demir", "Zara Whitaker", "Ada Kovacs", "Bram de Vries", "Chloe Dubois"
    };

    private static readonly (string Name, string Grade)[] Support =
    {
        ("Ewan McLeod", "Theatre porter"), ("Fatima Yusuf", "Healthcare assistant"), ("George Baptiste", "Theatre support worker"),
        ("Holly Chen", "Decontamination technician"), ("Ibrahim Kamara", "Theatre porter"), ("Josie Turner", "Healthcare assistant"),
        ("Kofi Boateng", "Domestic team lead"), ("Lena Richter", "Stores coordinator")
    };

    private static readonly string[] TeamNames =
    {
        "Aster", "Birch", "Cedar", "Dahlia", "Elm", "Fern", "Hazel", "Iris", "Juniper", "Laurel", "Maple", "Nettle",
        "Oak", "Poppy", "Rowan", "Sorrel", "Tansy", "Willow", "Yarrow", "Alder", "Bramble", "Clover", "Heather", "Linden"
    };

    private static readonly string[] Wards = { "Aldergrove Ward", "Beech Ward", "Cedar Day Unit", "Kingfisher Cardiac Ward", "Heron Neuro Ward", "Larch Ward", "Day Surgery Unit", "Willow Ward" };
    private static readonly string[] Allergies = { "None known", "None known", "None known", "Penicillin", "Latex", "Chlorhexidine", "Codeine", "Elastoplast" };

    public static string ScenarioName(Scenario s) => s switch
    {
        Scenario.QuietMorning => "Quiet morning",
        Scenario.FullDepartment => "Fully occupied department",
        Scenario.Delays => "Unexpected procedure delays",
        Scenario.EquipmentOutage => "Temporary equipment unavailability",
        Scenario.EndOfDay => "End-of-day transition",
        _ => s.ToString()
    };

    public static double ScenarioStart(Scenario s) => s switch
    {
        Scenario.QuietMorning => 7 * 60 + 50,
        Scenario.FullDepartment => 11 * 60 + 20,
        Scenario.Delays => 10 * 60 + 40,
        Scenario.EquipmentOutage => 10 * 60 + 5,
        Scenario.EndOfDay => 18 * 60 + 5,
        _ => 9 * 60
    };

    public static Hospital Build(Scenario scenario, DateTime date)
    {
        var rng = new Random(4711);
        var specs = SpecialityDefs.Select(d => new Speciality(d.Code, d.Name, Color.Parse(d.Hex))).ToList();
        Speciality Spec(string code) => specs.First(s => s.Code == code);

        var theatres = Enumerable.Range(1, 12).Select(i => new Theatre
        {
            Number = i,
            Speciality = Spec(TheatreSpecs[i - 1]),
            Wing = i <= 6 ? "North wing" : "South wing"
        }).ToList();

        // ---- Staff ----
        var staff = new List<StaffMember>();
        var n = 0;
        foreach (var (name, spec) in Surgeons)
            staff.Add(new StaffMember { Id = $"S{++n:000}", Name = name, ShortName = Short(name), Role = StaffRole.Surgeon, Grade = "Consultant surgeon", Speciality = Spec(spec), ShiftStart = 7 * 60 + 30, ShiftEnd = 20 * 60 + 30 });
        foreach (var name in Anaesthetists)
            staff.Add(new StaffMember { Id = $"S{++n:000}", Name = name, ShortName = Short(name), Role = StaffRole.Anaesthetist, Grade = n % 3 == 0 ? "Specialty doctor" : "Consultant anaesthetist", ShiftStart = 7 * 60 + 30, ShiftEnd = 20 * 60 + 30 });
        foreach (var name in ScrubNurses)
            staff.Add(new StaffMember { Id = $"S{++n:000}", Name = name, ShortName = Short(name), Role = StaffRole.ScrubNurse, Grade = n % 4 == 0 ? "Senior scrub practitioner" : "Scrub nurse", ShiftStart = 7 * 60 + 30, ShiftEnd = 20 * 60 + 30 });
        foreach (var name in Circulating)
            staff.Add(new StaffMember { Id = $"S{++n:000}", Name = name, ShortName = Short(name), Role = StaffRole.CirculatingNurse, Grade = n % 2 == 0 ? "Operating department practitioner" : "Circulating nurse", ShiftStart = 7 * 60 + 30, ShiftEnd = 20 * 60 + 30 });
        foreach (var (name, grade) in Support)
        {
            var early = n % 2 == 0;
            staff.Add(new StaffMember { Id = $"S{++n:000}", Name = name, ShortName = Short(name), Role = StaffRole.Support, Grade = grade, ShiftStart = early ? 7 * 60 : 11 * 60, ShiftEnd = early ? 15 * 60 + 30 : 21 * 60 });
        }

        foreach (var s in staff)
        {
            var stagger = (s.Id.GetHashCode() & 0x7fffffff) % 3 * 10;
            if (s.Role == StaffRole.Support)
            {
                s.Breaks.Add((s.ShiftStart + 240 + stagger, s.ShiftStart + 270 + stagger, "Lunch break"));
                s.Breaks.Add((s.ShiftStart + 120, s.ShiftStart + 135, "Tea break"));
            }
            else
            {
                s.Breaks.Add((13 * 60, 13 * 60 + 30, "Lunch break"));
                if (s.Role != StaffRole.Surgeon)
                    s.Breaks.Add((16 * 60 + 30 + stagger, 16 * 60 + 45 + stagger, "Relief break"));
            }
        }

        var surgeons = staff.Where(s => s.Role == StaffRole.Surgeon).ToList();
        var anaes = staff.Where(s => s.Role == StaffRole.Anaesthetist).ToList();
        var scrubs = staff.Where(s => s.Role == StaffRole.ScrubNurse).ToList();
        var circs = staff.Where(s => s.Role == StaffRole.CirculatingNurse).ToList();

        // ---- Teams: one per theatre session ----
        var teams = new List<SurgicalTeam>();
        var specUse = new Dictionary<string, int>();
        for (var session = 0; session < 2; session++)
        {
            foreach (var t in theatres)
            {
                var pool = surgeons.Where(s => s.Speciality == t.Speciality).ToList();
                specUse.TryGetValue(t.Speciality.Code, out var used);
                var surgeon = pool[used % pool.Count];
                specUse[t.Speciality.Code] = used + 1;
                var idx = t.Number - 1;
                var team = new SurgicalTeam
                {
                    Name = $"Team {TeamNames[session * 12 + idx]}",
                    Speciality = t.Speciality,
                    Surgeon = surgeon,
                    Anaesthetist = anaes[idx],
                    Scrub = scrubs[(idx + session * 12) % scrubs.Count],
                    Circulating = circs[(idx + session * 13) % circs.Count]
                };
                teams.Add(team);
                foreach (var m in team.Members)
                    m.Team = string.IsNullOrEmpty(m.Team) ? team.Name : m.Team.Contains(team.Name) ? m.Team : $"{m.Team} / {team.Name}";
            }
        }
        foreach (var s in staff.Where(s => string.IsNullOrEmpty(s.Team)))
            s.Team = s.Role == StaffRole.Support ? "Theatre support pool" : "Floating cover";

        // ---- Equipment ----
        var equipment = new List<EquipmentItem>();
        void AddKind(EquipmentKind kind, string model, int count, Func<int, string> home)
        {
            for (var i = 1; i <= count; i++)
                equipment.Add(new EquipmentItem
                {
                    Id = $"{EquipmentCatalog.Prefix(kind)}-{i:00}",
                    Kind = kind,
                    Model = model,
                    HomeLocation = home(i),
                    Serial = $"{EquipmentCatalog.Prefix(kind)}{2019 + i % 6}-{rng.Next(1000, 9999)}"
                });
        }

        AddKind(EquipmentKind.SurgicalLight, "Lumen M4 mobile light", 3, i => "North equipment store");
        AddKind(EquipmentKind.OperatingTable, "Meridian specialist table", 3, i => i == 1 ? "Ortho bay" : "South equipment store");
        AddKind(EquipmentKind.Ultrasound, "Sonata point-of-care ultrasound", 4, i => i <= 2 ? "North equipment store" : "South equipment store");
        AddKind(EquipmentKind.EndoscopyTower, "Vista 4K endoscopy tower", 7, i => i <= 3 ? "North equipment store" : "South equipment store");
        AddKind(EquipmentKind.CArm, "Orbis mobile C-arm", 4, i => "Imaging bay");
        AddKind(EquipmentKind.Microscope, "Optra surgical microscope", 5, i => i <= 2 ? "Theatre 11 annex" : "North equipment store");
        AddKind(EquipmentKind.Robot, "Vela robotic system", 2, i => "Robotics suite");
        AddKind(EquipmentKind.Electrosurgical, "Arcus electrosurgical unit", 6, i => i <= 3 ? "North equipment store" : "South equipment store");
        AddKind(EquipmentKind.HeartLung, "Pulse perfusion system", 2, i => "Perfusion store");
        AddKind(EquipmentKind.Navigation, "Atlas optical navigation", 2, i => "Neuro annex");
        AddKind(EquipmentKind.Anaesthesia, "Halo advanced anaesthesia workstation", 3, i => "Anaesthetic store");
        AddKind(EquipmentKind.Laser, "Corona holmium laser", 2, i => "Laser cupboard");

        equipment.First(e => e.Id == "LUM-03").Outages.Add((7 * 60, 21 * 60, "Annual service by manufacturer"));
        equipment.First(e => e.Id == "ESU-06").Outages.Add((14 * 60, 16 * 60, "Planned electrical safety inspection"));

        // ---- Today's list ----
        var procedures = new List<Procedure>();
        var caseNo = 2401;
        var prng = new Random(1234);
        foreach (var t in theatres)
        {
            for (var session = 0; session < 2; session++)
            {
                var team = teams[session * 12 + t.Number - 1];
                double cursor = session == 0 ? 7 * 60 + 45 : 13 * 60 + 30;
                var limit = session == 0 ? 13 * 60 + 5 : 19 * 60 + 50;
                var cat = Catalogue[t.Speciality.Code];
                var guard = 0;
                while (guard++ < 12)
                {
                    var entry = cat[prng.Next(cat.Length)];
                    var dur = Round5(prng.Next(entry.Min, entry.Max + 1));
                    var handover = Round5(prng.Next(10, 16));
                    var cleaning = Round5(prng.Next(15, 26));
                    var total = entry.Prep + dur + handover + cleaning;
                    if (cursor + total > limit)
                    {
                        // try the shortest option to fill the remainder of the session
                        entry = cat.OrderBy(c => c.Min).First();
                        dur = Round5(entry.Min);
                        total = entry.Prep + dur + handover + cleaning;
                        if (cursor + total > limit) break;
                    }

                    var p = MakeProcedure(prng, ref caseNo, entry, t, team, cursor, dur, handover, cleaning);
                    procedures.Add(p);
                    t.Cases.Add(p);
                    cursor += total + Round5(prng.Next(0, 3) * 5);
                }
            }
        }

        // Illustrative cross-cover: one afternoon case borrows a colleague's anaesthetist.
        var cover = procedures.FirstOrDefault(p => p.Theatre.Number == 9 && p.Start >= 14 * 60 && p.Start < 16 * 60);
        if (cover != null)
        {
            cover.Anaesthetist = anaes[7];
            cover.DelayReason = "anaesthetist cross-cover";
        }

        // ---- Scenario adjustments ----
        var scripted = new List<FeedEvent>
        {
            Scripted(7 * 60 + 35, FeedKind.Equipment, "Delivery", "Sterile instrument sets delivered", "Central sterile services · 46 trays to North store", "END-01"),
            Scripted(8 * 60 + 5, FeedKind.Theatre, "Briefing", "Team briefings complete", "All open lists briefed · WHO checklist active", "1"),
            Scripted(9 * 60 + 20, FeedKind.Procedure, "Blood bank", "Cross-matched units ready", "2 units for cardiothoracic list · Theatre 03", "3"),
            Scripted(10 * 60 + 45, FeedKind.Equipment, "Delivery", "Replacement laparoscope delivered", "Vista 30° scope to South store", "END-05"),
            Scripted(12 * 60 + 10, FeedKind.Equipment, "Delivery", "Hip implant consignment received", "Ortho bay · lot verified by stores", "TBL-01"),
            Scripted(14 * 60 + 30, FeedKind.Theatre, "Recovery", "Recovery capacity update", "Three recovery bays free · no holds", "7"),
            Scripted(16 * 60 + 5, FeedKind.Equipment, "Engineering", "ESU-04 safety test passed", "Arcus electrosurgical unit returned to stock", "ESU-04"),
            Scripted(17 * 60 + 40, FeedKind.Theatre, "Staffing", "Evening handover scheduled", "Night coordinator briefing at 19:45 · Theatre 05 on call", "5"),
        };

        switch (scenario)
        {
            case Scenario.QuietMorning:
                foreach (var tn in new[] { 3, 6, 10 })
                {
                    var t = theatres[tn - 1];
                    foreach (var c in t.Cases.Where(c => c.Start < 9 * 60 + 30).ToList())
                        c.Start += 95;
                }
                break;
            case Scenario.FullDepartment:
            {
                var t5 = theatres[4];
                var urgent = MakeProcedure(prng, ref caseNo, new CatalogueEntry("Emergency laparotomy", 120, 120, new[] { EquipmentKind.Electrosurgical }, 25), t5, teams[16], 15 * 60 + 10, 120, 15, 20, "Urgent · NCEPOD 2");
                procedures.Add(urgent);
                t5.Cases.Add(urgent);
                var t1 = theatres[0];
                var trauma = MakeProcedure(prng, ref caseNo, new CatalogueEntry("Hip fracture fixation", 75, 75, new[] { EquipmentKind.CArm, EquipmentKind.OperatingTable }), t1, teams[12], 19 * 60 + 5, 75, 10, 20, "Urgent · trauma");
                procedures.Add(trauma);
                t1.Cases.Add(trauma);
                foreach (var c in procedures.Where(c => c.Start < 11 * 60).Take(10)) c.OverrunMinutes = 10;
                break;
            }
            case Scenario.Delays:
                SetOverrun(theatres[2], 0, 55, "unexpected adhesions");
                SetOverrun(theatres[3], 0, 40, "frozen section awaited");
                SetOverrun(theatres[11], 0, 30, "conversion to open");
                SetOverrun(theatres[8], 1, 25, "difficult airway");
                SetLate(theatres[6], 1, 35, "patient transport delayed");
                SetLate(theatres[0], 2, 25, "consent re-check");
                break;
            case Scenario.EquipmentOutage:
                equipment.First(e => e.Id == "IMG-02").Outages.Add((9 * 60 + 30, 15 * 60 + 30, "Generator fault · engineer attending"));
                equipment.First(e => e.Id == "END-03").Outages.Add((8 * 60 + 50, 13 * 60 + 20, "Failed leak test · sent for repair"));
                equipment.First(e => e.Id == "ROB-01").Outages.Add((11 * 60 + 30, 13 * 60 + 40, "Instrument arm calibration"));
                equipment.First(e => e.Id == "MIC-02").Outages.Add((10 * 60 + 15, 12 * 60, "Light source failure"));
                break;
            case Scenario.EndOfDay:
                SetOverrun(theatres[2], 0, 30, "complex anatomy");
                SetOverrun(theatres[7], 1, 20, "additional procedure consented");
                SetOverrun(theatres[3], 1, 35, "intra-operative imaging");
                break;
        }

        // ---- Equipment allocation (greedy, avoiding clashes where stock allows) ----
        foreach (var p in procedures.OrderBy(p => p.Start))
        {
            foreach (var kind in p.RequiredKinds)
            {
                var candidates = equipment.Where(e => e.Kind == kind).ToList();
                var s = p.Start;
                var e = p.Start + p.PrepMinutes + p.DurationMinutes;
                EquipmentItem? pick = null;
                var best = double.MaxValue;
                foreach (var c in candidates)
                {
                    double clash = 0;
                    foreach (var r in c.Reservations)
                    {
                        var rs = r.Start;
                        var re = r.Start + r.PrepMinutes + r.DurationMinutes + c.ReprocessMinutes;
                        clash += Math.Max(0, Math.Min(e + c.ReprocessMinutes, re) - Math.Max(s, rs));
                    }
                    foreach (var o in c.Outages.Where(o => o.Reason.StartsWith("Annual")))
                        clash += 10000;
                    if (clash < best) { best = clash; pick = c; }
                }
                if (pick != null)
                {
                    p.Equipment.Add(pick);
                    pick.Reservations.Add(p);
                }
            }
        }

        var hospital = new Hospital
        {
            Scenario = scenario,
            ScenarioStart = ScenarioStart(scenario),
            Date = date,
            Specialities = specs,
            Theatres = theatres,
            Staff = staff,
            Teams = teams,
            Equipment = equipment,
            Procedures = procedures,
            History = BuildHistory(date, specs, theatres),
            ScriptedEvents = scripted
        };
        hospital.AdvanceTo(hospital.ScenarioStart);
        hospital.Recompute(notify: false);
        return hospital;

        void SetOverrun(Theatre t, int index, double minutes, string reason)
        {
            var c = t.Cases.OrderBy(c => c.Start).ElementAtOrDefault(index);
            if (c == null) return;
            c.OverrunMinutes = minutes;
            c.DelayReason = reason;
        }

        void SetLate(Theatre t, int index, double minutes, string reason)
        {
            var c = t.Cases.OrderBy(c => c.Start).ElementAtOrDefault(index);
            if (c == null) return;
            c.LateStartMinutes = minutes;
            c.DelayReason = reason;
        }
    }

    private static Procedure MakeProcedure(Random rng, ref int caseNo, CatalogueEntry entry, Theatre t, SurgicalTeam team, double start, double dur, double handover, double cleaning, string priority = "Elective")
    {
        var spec = t.Speciality;
        var female = spec.Code == "GYN" || (spec.Code == "PLA" && entry.Name.Contains("breast")) || (spec.Code != "URO" && rng.NextDouble() < 0.5);
        if (entry.Name.Contains("prostat")) female = false;
        var ageMin = spec.Code is "OPH" or "CTH" or "VAS" ? 55 : spec.Code == "ENT" ? 18 : 24;
        var age = rng.Next(ageMin, 89);
        var patient = new Patient
        {
            Mrn = $"LH-{rng.Next(100, 999)}-{rng.Next(100, 999)}",
            Initials = $"{(char)('A' + rng.Next(26))}.{(char)('A' + rng.Next(26))}.",
            Age = age,
            Sex = female ? "F" : "M",
            Asa = Math.Clamp(1 + (age > 70 ? 1 : 0) + rng.Next(0, 3), 1, 4),
            Ward = spec.Code == "CTH" ? Wards[3] : spec.Code == "NEU" ? Wards[4] : dur < 50 ? Wards[6] : Wards[rng.Next(Wards.Length)],
            Allergies = Allergies[rng.Next(Allergies.Length)],
            Admission = dur < 50 ? "Day case" : dur < 100 ? "23-hour stay" : "Inpatient",
            Bmi = Math.Round(19 + rng.NextDouble() * 17, 1)
        };

        var p = new Procedure
        {
            Id = $"SX-{caseNo++}",
            Name = entry.Name,
            Speciality = spec,
            Patient = patient,
            Team = team,
            Theatre = t,
            Start = start,
            PrepMinutes = entry.Prep,
            DurationMinutes = dur,
            HandoverMinutes = handover,
            CleaningMinutes = cleaning,
            Surgeon = team.Surgeon,
            Anaesthetist = team.Anaesthetist,
            Scrub = team.Scrub,
            Circulating = team.Circulating,
            Priority = priority,
            Anaesthetic = spec.Code == "OPH" ? (rng.NextDouble() < 0.7 ? "Local with sedation" : "General") : dur < 45 && rng.NextDouble() < 0.3 ? "Spinal" : "General",
            Side = entry.Name.Contains("hip") || entry.Name.Contains("knee") || entry.Name.Contains("Shoulder") || entry.Name.Contains("cataract") || entry.Name.Contains("Carpal") || entry.Name.Contains("Carotid") || entry.Name.Contains("hernia")
                ? (rng.NextDouble() < 0.5 ? "Left" : "Right") : "N/A"
        };
        p.RequiredKinds.AddRange(entry.Kinds);
        return p;
    }

    private static FeedEvent Scripted(double time, FeedKind kind, string cat, string title, string detail, string target) => new()
    {
        Time = time, Kind = kind, Category = cat, Title = title, Detail = detail, TargetId = target,
        Accent = kind == FeedKind.Equipment ? Palette.ApricotDeep : Palette.CobaltMid
    };

    private static double Round5(double v) => Math.Round(v / 5) * 5;

    private static string Short(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts[0] is "Mr" or "Ms" or "Dr")
            return $"{parts[0]} {parts[^1]}";
        return $"{parts[0][0]}. {parts[^1]}";
    }

    private static List<HistoryDay> BuildHistory(DateTime today, List<Speciality> specs, List<Theatre> theatres)
    {
        var rng = new Random(9001);
        var days = new List<HistoryDay>();
        string[] notes = { "Steriliser fault in CSSD", "Two late cancellations", "Bank holiday cover", "Recovery at capacity", "New turnaround protocol trial", "Staff training afternoon" };
        for (var d = 28; d >= 1; d--)
        {
            var date = today.AddDays(-d);
            var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var day = new HistoryDay { Date = date };
            var progress = (28 - d) / 27.0;
            var baseTurn = 34 - 8 * progress;
            var badDay = rng.NextDouble() < 0.12;
            if (badDay) { baseTurn += 9; day.Note = notes[rng.Next(notes.Length)]; }
            if (d == 18) { day.Note = "New turnaround protocol introduced"; }
            var open = weekend ? new[] { 1, 5, 7 } : Enumerable.Range(1, 12).ToArray();
            foreach (var t in theatres)
            {
                var td = new HistoryTheatreDay { Theatre = t.Number };
                day.Theatres.Add(td);
                var sessionStart = 8 * 60.0;
                var sessionEnd = 20 * 60.0;
                if (!open.Contains(t.Number))
                {
                    td.IdleMinutes = 0;
                    continue;
                }

                var cat = Catalogue[t.Speciality.Code];
                var cursor = sessionStart + rng.Next(0, 4) * 5;
                if (weekend) sessionEnd = 17 * 60;
                while (true)
                {
                    var entry = cat[rng.Next(cat.Length)];
                    var dur = Round5(rng.Next(entry.Min, entry.Max + 1) * (0.92 + rng.NextDouble() * 0.25));
                    var prep = entry.Prep + rng.Next(-5, 10);
                    if (cursor + prep + dur > sessionEnd) break;
                    td.Segments.Add((cursor, cursor + prep, 0, t.Speciality));
                    td.Segments.Add((cursor + prep, cursor + prep + dur, 1, t.Speciality));
                    td.PrepMinutes += prep;
                    td.ProcedureMinutes += dur;
                    td.Cases++;
                    day.Durations.Add((t.Speciality, dur));
                    cursor += prep + dur;
                    var specFactor = t.Speciality.Code is "CTH" or "NEU" ? 1.25 : t.Speciality.Code == "OPH" ? 0.6 : 1.0;
                    var turn = Math.Max(10, Round5(baseTurn * specFactor + (rng.NextDouble() - 0.4) * 18));
                    if (cursor + turn > sessionEnd) break;
                    td.Segments.Add((cursor, cursor + turn, 2, t.Speciality));
                    td.TurnaroundMinutes += turn;
                    day.Turnarounds.Add((t.Speciality, turn));
                    cursor += turn;
                    if (cursor > 13 * 60 && cursor < 13 * 60 + 40 && rng.NextDouble() < 0.6) cursor = 13 * 60 + 40;
                }

                td.IdleMinutes = Math.Max(0, (sessionEnd - sessionStart) - td.ProcedureMinutes - td.PrepMinutes - td.TurnaroundMinutes);
            }

            var all = day.Turnarounds.Select(x => x.Minutes).OrderBy(x => x).ToList();
            day.MedianTurnaround = all.Count == 0 ? 0 : all[all.Count / 2];
            days.Add(day);
        }

        return days;
    }
}
