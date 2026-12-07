using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LinneaDental.Drawing;
using LinneaDental.Models;

namespace LinneaDental.Services;

/// <summary>
/// Builds the fictional practice: practitioners, patients, charts, examinations, imaging,
/// correspondence and several weeks of appointments. Everything is seeded, so the same day
/// always produces the same practice. Nothing here describes a real person.
/// </summary>
public static class DataGenerator
{
    private static readonly (string First, string Last, int Presentation)[] People =
    {
        ("Elin", "Bergström", 0), ("Oskar", "Nyberg", 1), ("Freja", "Dahl", 0), ("Henrik", "Solberg", 1),
        ("Saga", "Lindholm", 0), ("Mikkel", "Thorsen", 1), ("Liv", "Andersson", 0), ("Anton", "Wikström", 1),
        ("Ida", "Karlsen", 0), ("Jonas", "Ekström", 1), ("Maren", "Holt", 0), ("Viktor", "Sandberg", 1),
        ("Nora", "Vestergaard", 0), ("Leo", "Fagerlund", 1), ("Astrid", "Moen", 0), ("Kasper", "Lund", 1),
        ("Tuva", "Hansen", 0), ("Rasmus", "Öberg", 1), ("Signe", "Brandt", 0), ("Amir", "Rahimi", 1),
        ("Yuki", "Tanaka-Berg", 0), ("Samuel", "Okoro", 1), ("Clara", "Nordin", 0), ("Matteo", "Rossi-Lind", 1)
    };

    // The first twenty-four people are written out by hand; the rest of the register is composed from these pools.
    private const int PatientCount = 160;

    private static readonly string[][] FirstNames =
    {
        new[]
        {
            "Agnes", "Alma", "Annika", "Britt", "Cecilia", "Dagny", "Ebba", "Edith", "Embla", "Ester", "Frida", "Greta", "Hanna",
            "Hedda", "Helga", "Ingeborg", "Iris", "Johanna", "Karin", "Kerstin", "Lea", "Lovisa", "Malin", "Marit", "Mette", "Nanna",
            "Oda", "Ragnhild", "Runa", "Sanna", "Selma", "Sigrid", "Siv", "Solveig", "Stina", "Thea", "Tilde", "Tove", "Ulla", "Vera",
            "Vilma", "Ylva", "Aino", "Leila", "Mei", "Priya", "Zofia", "Amara"
        },
        new[]
        {
            "Aksel", "Albin", "Arvid", "Axel", "Birger", "Bo", "Dag", "Edvin", "Einar", "Elias", "Erik", "Felix", "Filip", "Finn",
            "Gustav", "Halvard", "Hugo", "Isak", "Ivar", "Jakob", "Johan", "Karl", "Kristian", "Lars", "Ludvig", "Magnus", "Malte",
            "Nils", "Olav", "Otto", "Per", "Rolf", "Sigurd", "Sven", "Theo", "Tobias", "Torsten", "Ulrik", "Vidar", "Walter", "Yngve",
            "Emre", "Kofi", "Tomasz", "Rafael", "Arjun", "Hamid", "Stellan"
        }
    };

    private static readonly string[] LastNames =
    {
        "Ahlgren", "Almqvist", "Backman", "Berggren", "Bjørnstad", "Blom", "Borg", "Carlsson", "Dahlberg", "Edvardsen", "Eklund",
        "Engström", "Falk", "Forsberg", "Gran", "Haugen", "Hedlund", "Hellström", "Holmberg", "Isaksen", "Jakobsen", "Johansson",
        "Kjeldsen", "Knutsen", "Kvist", "Larsen", "Lindahl", "Lindgren", "Lundqvist", "Malm", "Mikkelsen", "Myhre", "Nielsen",
        "Nilsson", "Norberg", "Nygaard", "Olsen", "Palm", "Persson", "Qvist", "Rask", "Ravn", "Rosén", "Sjöberg", "Skog", "Stenberg",
        "Strand", "Sund", "Svensson", "Thorn", "Ulvestad", "Vik", "Wallin", "Westberg", "Åkesson", "Östlund", "Demir", "Mensah",
        "Nowak", "Silva", "Patel", "Karimi"
    };

    private static readonly string[] MoreOccupations =
    {
        "Boat builder", "Librarian", "Midwife", "Cabinetmaker", "Museum curator", "Violin teacher", "Marine biologist", "Florist",
        "Tram driver", "Architect", "Weaver", "Nursery teacher", "Stonemason", "Radio producer", "Beekeeper", "Pharmacist",
        "Graphic designer", "Forester", "Clockmaker", "Journalist", "Pastry chef", "Surveyor", "Potter", "Ski instructor",
        "Veterinary nurse", "Retired schoolteacher", "Typographer", "Electrician", "Gardener", "Organ builder", "Sailmaker",
        "Photographer", "Social worker", "Postal carrier", "Meteorologist", "Upholsterer", "Retired engineer", "Cheesemaker",
        "Medical student", "Bicycle mechanic"
    };

    private static readonly int[] Ages = { 34, 58, 27, 71, 45, 39, 63, 22, 51, 29, 76, 47, 19, 66, 55, 31, 24, 68, 42, 37, 49, 60, 82, 33 };

    private static readonly string[] Occupations =
    {
        "Landscape architect", "Ferry captain", "Ceramicist", "Retired cartographer", "Paediatric nurse", "Furniture maker",
        "Choir director", "Engineering student", "Bookbinder", "Sound designer", "Retired botanist", "Structural engineer",
        "Apprentice baker", "Glassblower", "Harbour pilot", "Illustrator", "Physiotherapy student", "Orchard keeper",
        "Textile conservator", "Software architect", "Translator", "Secondary-school teacher", "Retired lighthouse keeper", "Chef"
    };

    private static readonly string[] Streets =
    {
        "Björkvägen", "Havnegade", "Lindallén", "Strandveien", "Rönnstigen", "Kirkegata", "Ängsgatan", "Fjordveien", "Mossvägen", "Sølvgade"
    };

    private static readonly string[] Towns = { "Saltvik", "Lindö", "Nordhamn", "Älvsund", "Granholm" };

    private static readonly string[] AlertPool =
    {
        "Penicillin allergy", "Latex sensitivity", "Prefers short visits", "Anticoagulant medication", "Type 2 diabetes",
        "Wears a night guard", "Needle-averse", "Strong gag reflex", "Asthma, carries inhaler"
    };

    private static readonly string[] NotePool =
    {
        "Prefers morning appointments.", "Interested in whitening options.", "Reports sensitivity to cold on the upper left.",
        "Plays the trumpet; mindful of anterior work.", "Likes a written summary after each visit.", "Uses an electric brush and interdental brushes daily.",
        "Asked about replacing older restorations over time.", "Travels often; book visits well ahead.", "Grinds at night during busy periods.",
        "Would like visits kept unhurried.", "Brings reading glasses for treatment discussions.", "Enjoys a tea in the garden room beforehand."
    };

    public static ClinicData Create(DateTime today)
    {
        today = today.Date;
        var data = new ClinicData { Version = AppState.DataVersion, Anchor = today };
        var id = 1;
        int NextId() => id++;

        data.Practitioners.AddRange(new[]
        {
            new Practitioner { Id = 1, Name = "Dr Astrid Lindqvist", Role = "Principal dentist", Initials = "AL", Room = "Birch Room",
                Types = { AppointmentType.Examination, AppointmentType.Restorative, AppointmentType.Consultation, AppointmentType.Emergency } },
            new Practitioner { Id = 2, Name = "Dr Emil Sørensen", Role = "Endodontics and restorative", Initials = "ES", Room = "Linden Room",
                Types = { AppointmentType.Restorative, AppointmentType.Endodontic, AppointmentType.Examination, AppointmentType.Emergency } },
            new Practitioner { Id = 3, Name = "Maja Holm", Role = "Dental hygienist", Initials = "MH", Room = "Rowan Room",
                Types = { AppointmentType.Hygiene } },
            new Practitioner { Id = 4, Name = "Dr Ingrid Aalto", Role = "Oral surgery and orthodontics", Initials = "IA", Room = "Alder Room",
                Types = { AppointmentType.Surgery, AppointmentType.Orthodontic, AppointmentType.Consultation } }
        });

        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var windowStart = monday.AddDays(-21);
        var windowEnd = monday.AddDays(28);

        // ── Patients, charts, examinations ──
        var pendingToSchedule = new List<Procedure>();
        var visitsInWindow = new List<(int patient, int practitioner, DateTime day, AppointmentType type, string note)>();

        var itineraries = new List<Itinerary>();
        var names = new Random(5150);
        var taken = new HashSet<string>(People.Select(x => x.First + " " + x.Last));

        for (var i = 0; i < PatientCount; i++)
        {
            var rng = new Random(4201 + i * 7919);
            string first, last, occupation;
            int presentation, age;
            if (i < People.Length)
            {
                (first, last, presentation) = People[i];
                age = Ages[i];
                occupation = Occupations[i];
            }
            else
            {
                presentation = i % 2;
                do
                {
                    first = FirstNames[presentation][names.Next(FirstNames[presentation].Length)];
                    last = LastNames[names.Next(LastNames.Length)];
                } while (!taken.Add(first + " " + last));
                age = 18 + (int)(Math.Pow(names.NextDouble(), 0.85) * 68);
                occupation = age >= 70 && names.NextDouble() < 0.5
                    ? "Retired"
                    : MoreOccupations[(i * 7 + names.Next(3)) % MoreOccupations.Length];
                if (age < 24 && !occupation.Contains("student")) occupation = "Student";
            }
            var p = new Patient
            {
                Id = i + 1,
                First = first,
                Last = last,
                Presentation = presentation,
                Born = today.AddYears(-age).AddDays(-rng.Next(20, 340)),
                Phone = "+00 555 01" + rng.Next(10, 99) + " " + rng.Next(100, 999),
                Email = Ascii(first + "." + last) + "@example.invalid",
                Address = Streets[rng.Next(Streets.Length)] + " " + rng.Next(2, 88) + ", " + Towns[rng.Next(Towns.Length)],
                Occupation = occupation,
                Plan = Pick(rng, "Linnea Care membership", "Linnea Care membership", "Fee per visit", "Family plan"),
                PractitionerId = rng.NextDouble() < 0.58 ? 1 : 2,
                PortraitSeed = 77 + i * 131
            };
            if (rng.NextDouble() < 0.55) p.Alerts.Add(AlertPool[rng.Next(AlertPool.Length)]);
            if (rng.NextDouble() < 0.2)
            {
                var extra = AlertPool[rng.Next(AlertPool.Length)];
                if (!p.Alerts.Contains(extra)) p.Alerts.Add(extra);
            }
            p.Notes.Add(NotePool[(i * 5 + 1) % NotePool.Length]);
            if (rng.NextDouble() < 0.6) p.Notes.Add(NotePool[(i * 7 + 4) % NotePool.Length]);
            data.Patients.Add(p);

            var wear = Math.Clamp((age - 18) / 60.0 + rng.NextDouble() * 0.3 - 0.15, 0.02, 1);
            var cariesRisk = 0.25 + rng.NextDouble() * 0.75;
            var perioRisk = Math.Pow(rng.NextDouble(), 1.6) * (0.35 + wear * 0.75);
            var perioTrend = rng.NextDouble() * 1.9 - 0.45;

            // Examination dates, oldest first.
            var examCount = i < People.Length ? rng.Next(3, 7) : rng.Next(3, 5);
            var dates = new List<DateTime>();
            var d = Weekday(today.AddDays(-rng.Next(1, 150)));
            for (var k = 0; k < examCount; k++)
            {
                dates.Insert(0, d);
                d = Weekday(d.AddDays(-rng.Next(165, 250)));
            }
            p.Since = rng.NextDouble() < 0.5 ? dates[0] : dates[0].AddDays(-rng.Next(200, 2600));

            var state = Teeth.All.ToDictionary(t => t, _ => new ToothState());
            void Add(int tooth, Condition c, Surfaces s, DateTime date, string note, bool treatment, int practitioner)
            {
                data.Records.Add(new ToothRecord
                {
                    Id = NextId(), PatientId = p.Id, Tooth = tooth, Condition = c, Surfaces = s, Date = date,
                    PractitionerId = practitioner, Note = note, IsTreatment = treatment
                });
                state[tooth].Apply(c, s);
            }

            // Baseline: what was already present at the first examination.
            var first0 = dates[0];
            foreach (var t in Teeth.All)
            {
                var kind = Teeth.Kind(t);
                var posterior = !Teeth.IsAnterior(t);
                if (kind == ToothKind.ThirdMolar)
                {
                    if (rng.NextDouble() < 0.5 + wear * 0.25) Add(t, Condition.Missing, Surfaces.None, first0, age < 30 ? "Not erupted or previously removed." : "Removed in the past.", false, p.PractitionerId);
                    continue;
                }
                var r = rng.NextDouble();
                if (r < wear * 0.055 * (posterior ? 1.5 : 0.5))
                {
                    Add(t, Condition.Missing, Surfaces.None, first0, "Absent at first visit.", false, p.PractitionerId);
                    if (rng.NextDouble() < 0.35) Add(t, Condition.Implant, Surfaces.None, first0, "Implant-retained crown present at first visit.", false, p.PractitionerId);
                    continue;
                }
                if (r < wear * 0.16 * (posterior ? 1.3 : 0.45))
                {
                    if (rng.NextDouble() < 0.45) Add(t, Condition.RootCanal, Surfaces.None, first0, "Root filling present, apex settled.", false, p.PractitionerId);
                    Add(t, Condition.Crown, Surfaces.None, first0, "Existing crown, margins intact.", false, p.PractitionerId);
                    continue;
                }
                if (posterior && rng.NextDouble() < wear * 0.3)
                    Add(t, Condition.Amalgam, PosteriorSurfaces(rng), first0, "Existing amalgam, serviceable.", false, p.PractitionerId);
                else if (rng.NextDouble() < 0.07 + wear * 0.1)
                    Add(t, Condition.Composite, posterior ? PosteriorSurfaces(rng) : AnteriorSurfaces(rng), first0, "Existing composite, good colour match.", false, p.PractitionerId);
                else if (Teeth.IsMolar(t) && age < 32 && rng.NextDouble() < 0.34)
                    Add(t, Condition.Sealant, Surfaces.Occlusal, first0, "Fissure sealant intact.", false, p.PractitionerId);
                else if (Teeth.IsUpper(t) && Teeth.IsAnterior(t) && rng.NextDouble() < 0.02 + wear * 0.05)
                    Add(t, Condition.Veneer, Surfaces.None, first0, "Porcelain veneer present.", false, p.PractitionerId);
            }

            // Each later examination finds something, and what was found earlier gets treated in between.
            var openCaries = new List<(int tooth, Surfaces s)>();
            var openFracture = new List<int>();
            for (var k = 0; k < examCount; k++)
            {
                var examDate = dates[k];
                var isLast = k == examCount - 1;
                var findings = new List<string>();

                if (k > 0)
                {
                    var treatDay = Weekday(dates[k - 1].AddDays(rng.Next(12, 40)));
                    if (treatDay >= examDate) treatDay = Weekday(dates[k - 1].AddDays(7));
                    foreach (var (tooth, s) in openCaries)
                    {
                        Add(tooth, Condition.Composite, s, treatDay, "Lesion removed and restored in composite.", true, 2 - (tooth % 2));
                        data.Procedures.Add(new Procedure
                        {
                            Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.CompositeFilling, Teeth = { tooth }, Surfaces = s,
                            Cost = Round5(Labels.TypicalCost(ProcedureKind.CompositeFilling) * (0.85 + rng.NextDouble() * 0.4)),
                            Status = ProcedureStatus.Completed, Date = treatDay, PractitionerId = 2 - (tooth % 2), Order = data.Procedures.Count + 1
                        });
                        if (treatDay >= windowStart) visitsInWindow.Add((p.Id, 2 - (tooth % 2), treatDay, AppointmentType.Restorative, "Composite restoration · " + tooth));
                    }
                    openCaries.Clear();
                    foreach (var tooth in openFracture)
                    {
                        var crownDay = Weekday(treatDay.AddDays(rng.Next(7, 21)));
                        if (crownDay >= examDate) crownDay = treatDay;
                        Add(tooth, Condition.Crown, Surfaces.None, crownDay, "Ceramic crown fitted over fractured cusp.", true, 1);
                        data.Procedures.Add(new Procedure
                        {
                            Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.Crown, Teeth = { tooth },
                            Cost = Round5(Labels.TypicalCost(ProcedureKind.Crown) * (0.9 + rng.NextDouble() * 0.25)),
                            Status = ProcedureStatus.Completed, Date = crownDay, PractitionerId = 1, Order = data.Procedures.Count + 1
                        });
                        if (crownDay >= windowStart) visitsInWindow.Add((p.Id, 1, crownDay, AppointmentType.Restorative, "Crown fit · " + tooth));
                    }
                    openFracture.Clear();

                    // An occasional implant for a long-standing gap.
                    if (k == examCount - 2 && wear > 0.45 && rng.NextDouble() < 0.4)
                    {
                        var gap = Teeth.All.FirstOrDefault(t => Teeth.Kind(t) != ToothKind.ThirdMolar && state[t].Missing);
                        if (gap != 0)
                        {
                            var day = Weekday(dates[k - 1].AddDays(rng.Next(40, 110)));
                            if (day < examDate)
                            {
                                Add(gap, Condition.Implant, Surfaces.None, day, "Implant fixture placed and restored with a crown.", true, 4);
                                data.Procedures.Add(new Procedure
                                {
                                    Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.ImplantPlacement, Teeth = { gap },
                                    Cost = Labels.TypicalCost(ProcedureKind.ImplantPlacement), Status = ProcedureStatus.Completed,
                                    Date = day, PractitionerId = 4, Order = data.Procedures.Count + 1
                                });
                            }
                        }
                    }
                }

                // New findings at this examination.
                if (k > 0 || rng.NextDouble() < 0.5)
                {
                    var candidates = Teeth.All.Where(t => !state[t].Missing && !state[t].Crown && !state[t].HasSurface(Condition.Caries)).ToList();
                    var n = rng.NextDouble() < cariesRisk * 0.75 ? (rng.NextDouble() < cariesRisk * 0.35 ? 2 : 1) : 0;
                    if (isLast && n == 0 && rng.NextDouble() < 0.55) n = 1;
                    for (var c = 0; c < n && candidates.Count > 0; c++)
                    {
                        var weighted = candidates.Where(t => !Teeth.IsAnterior(t)).ToList();
                        var pool = weighted.Count > 0 && rng.NextDouble() < 0.8 ? weighted : candidates;
                        var tooth = pool[rng.Next(pool.Count)];
                        candidates.Remove(tooth);
                        var s = Teeth.IsAnterior(tooth) ? AnteriorSurfaces(rng) : PosteriorSurfaces(rng);
                        if (state[tooth].Surface.Any(x => x is Condition.Amalgam or Condition.Composite)) s = rng.NextDouble() < 0.5 ? Surfaces.Mesial : Surfaces.Distal;
                        Add(tooth, Condition.Caries, s, examDate, Pick(rng, "Shadowing noted beneath the marginal ridge.", "Early cavitation, illustrative finding.", "Lesion visible on the bitewing image.", "Softened enamel on probing."), false, p.PractitionerId);
                        openCaries.Add((tooth, s));
                        findings.Add("caries on " + tooth + " (" + Teeth.SurfaceCode(s) + ")");
                    }
                    if (rng.NextDouble() < 0.16 + wear * 0.14)
                    {
                        var big = Teeth.All.Where(t => !state[t].Missing && !state[t].Crown && !state[t].Fracture && state[t].HasSurface(Condition.Amalgam)).ToList();
                        if (big.Count > 0)
                        {
                            var tooth = big[rng.Next(big.Count)];
                            Add(tooth, Condition.Fracture, Surfaces.None, examDate, "Hairline fracture across a cusp beside the old restoration.", false, p.PractitionerId);
                            openFracture.Add(tooth);
                            findings.Add("fracture line on " + tooth);
                        }
                    }
                    if (rng.NextDouble() < 0.3)
                    {
                        var sound = Teeth.All.Where(t => state[t].IsSound).ToList();
                        if (sound.Count > 0)
                        {
                            var tooth = sound[rng.Next(sound.Count)];
                            Add(tooth, Condition.Watch, Surfaces.None, examDate, Pick(rng, "Stained fissure, no softening. Review at next visit.", "Slight wear facet. Monitor.", "Early demineralisation, advised fluoride varnish."), false, p.PractitionerId);
                            findings.Add("area to watch on " + tooth);
                        }
                    }
                }

                // Periodontal record.
                var progress = examCount > 1 ? k / (double)(examCount - 1) : 0;
                var factor = Math.Clamp(1.0 - 0.3 * progress * perioTrend, 0.55, 1.5);
                var depths = new StringBuilder(PerioRecord.Sites);
                var recession = new StringBuilder(PerioRecord.Sites);
                var bleeding = new StringBuilder(PerioRecord.Sites);
                foreach (var t in Teeth.All)
                {
                    for (var site = 0; site < 6; site++)
                    {
                        if (state[t].Missing && !state[t].Implant)
                        {
                            depths.Append('0');
                            recession.Append('0');
                            bleeding.Append('0');
                            continue;
                        }
                        var inter = site % 3 != 1;
                        // A fixed character for each site, so a patient's pockets stay in the same places between examinations.
                        var local = Hash01(p.Id, t, site);
                        var v = 1.7 + perioRisk * 3.4 * factor * (Teeth.IsMolar(t) ? 1.3 : 0.95) * (inter ? 1.15 : 0.8) * (0.55 + local * 0.9) + (rng.NextDouble() - 0.5) * 0.7;
                        var mm = (int)Math.Clamp(Math.Round(v), 1, 9);
                        depths.Append((char)('0' + mm));
                        var rec = (int)Math.Clamp(Math.Round((wear * 1.7 + perioRisk * 1.3) * (0.2 + Hash01(p.Id + 7919, t, site)) - 0.75), 0, 4);
                        recession.Append((char)('0' + rec));
                        bleeding.Append(rng.NextDouble() < 0.04 + perioRisk * 0.5 * factor * (mm >= 4 ? 1.5 : 0.7) ? '1' : '0');
                    }
                }

                var summary = new StringBuilder();
                summary.Append(k == 0 ? "First comprehensive examination at the practice. " : "Routine examination. ");
                summary.Append(findings.Count == 0 ? "No new findings recorded. " : "Recorded " + string.Join(", ", findings) + ". ");
                summary.Append(perioRisk * factor > 0.55 ? "Gingival bleeding at several sites; interdental cleaning discussed. " : "Gingival tissues calm. ");
                summary.Append("Soft tissues unremarkable.");
                data.Exams.Add(new Exam
                {
                    Id = NextId(), PatientId = p.Id, Date = examDate, PractitionerId = p.PractitionerId, Summary = summary.ToString(),
                    Perio = new PerioRecord { Depths = depths.ToString(), Recession = recession.ToString(), Bleeding = bleeding.ToString() }
                });
                if (examDate >= windowStart) visitsInWindow.Add((p.Id, p.PractitionerId, examDate, AppointmentType.Examination, "Routine examination"));
            }

            // Imaging, dated to the examinations it was taken at.
            void Image(ImageKind kind, DateTime date, string caption)
            {
                var img = new ImageAsset { Id = NextId(), PatientId = p.Id, Kind = kind, Date = date, Seed = rng.Next(1, 1 << 20), Caption = caption };
                data.Images.Add(img);
            }
            var lastExam = dates[^1];
            Image(ImageKind.Panoramic, dates[0], "Baseline panoramic view");
            if (examCount >= 4) Image(ImageKind.Panoramic, lastExam, "Follow-up panoramic view");
            if (examCount >= 3)
            {
                Image(ImageKind.BitewingRight, dates[^2], "Bitewing, right side");
                Image(ImageKind.BitewingLeft, dates[^2], "Bitewing, left side");
            }
            Image(ImageKind.BitewingRight, lastExam, "Bitewing, right side");
            Image(ImageKind.BitewingLeft, lastExam, "Bitewing, left side");
            Image(ImageKind.IntraoralFrontal, dates[0], "Frontal view at first visit");
            Image(ImageKind.IntraoralFrontal, lastExam, "Frontal view");
            Image(ImageKind.IntraoralUpper, lastExam, "Upper arch, mirror view");
            Image(ImageKind.IntraoralLower, lastExam, "Lower arch, mirror view");

            // Seed annotations where an image shows a tooth with an open finding.
            foreach (var (tooth, s) in openCaries)
            {
                foreach (var img in data.Images.Where(x => x.PatientId == p.Id && x.Date == lastExam && Labels.IsRadiograph(x.Kind) && Labels.TeethShown(x.Kind).Contains(tooth)))
                {
                    var r = ImageLayout.ToothRegion(img.Kind, tooth);
                    img.Annotations.Add(new Annotation
                    {
                        Kind = AnnotationKind.Marker, X1 = r.Center.X, Y1 = r.Center.Y, X2 = r.Center.X, Y2 = r.Center.Y,
                        Text = "Illustrative shadow, " + tooth + " " + Teeth.SurfaceCode(s)
                    });
                }
            }

            // The plan that is still ahead.
            var order = 100;
            foreach (var (tooth, s) in openCaries)
            {
                var proc = new Procedure
                {
                    Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.CompositeFilling, Teeth = { tooth }, Surfaces = s,
                    Cost = Round5(Labels.TypicalCost(ProcedureKind.CompositeFilling) * (0.9 + rng.NextDouble() * 0.3)),
                    Status = ProcedureStatus.Proposed, PractitionerId = p.PractitionerId, Order = order++,
                    Note = "Restore the lesion recorded at the last examination."
                };
                data.Procedures.Add(proc);
                if (rng.NextDouble() < 0.6) pendingToSchedule.Add(proc);
            }
            foreach (var tooth in openFracture)
            {
                var proc = new Procedure
                {
                    Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.Crown, Teeth = { tooth },
                    Cost = Labels.TypicalCost(ProcedureKind.Crown), Status = ProcedureStatus.Proposed, PractitionerId = 1, Order = order++,
                    Note = "Protect the fractured cusp with full coverage."
                };
                data.Procedures.Add(proc);
                if (rng.NextDouble() < 0.4) pendingToSchedule.Add(proc);
            }
            var openGap = Teeth.All.FirstOrDefault(t => Teeth.Kind(t) != ToothKind.ThirdMolar && state[t].Missing);
            if (openGap != 0 && rng.NextDouble() < 0.6)
                data.Procedures.Add(new Procedure
                {
                    Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.ImplantPlacement, Teeth = { openGap },
                    Cost = Labels.TypicalCost(ProcedureKind.ImplantPlacement), Status = ProcedureStatus.Proposed, PractitionerId = 4, Order = order++,
                    Note = "Option discussed for the long-standing gap."
                });
            var hygiene = new Procedure
            {
                Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.Hygiene, Cost = Labels.TypicalCost(ProcedureKind.Hygiene),
                Status = ProcedureStatus.Proposed, PractitionerId = 3, Order = order++, Note = "Routine hygiene visit."
            };
            data.Procedures.Add(hygiene);
            if (rng.NextDouble() < 0.7) pendingToSchedule.Add(hygiene);
            itineraries.Add(new Itinerary(p, age, lastExam, openGap, hygiene,
                Teeth.All.FirstOrDefault(t => state[t].RootCanal),
                Teeth.All.FirstOrDefault(t => Teeth.Kind(t) == ToothKind.ThirdMolar && !state[t].Missing)));
            if (rng.NextDouble() < 0.22)
                data.Procedures.Add(new Procedure
                {
                    Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.Whitening, Cost = Labels.TypicalCost(ProcedureKind.Whitening),
                    Status = ProcedureStatus.Proposed, PractitionerId = 3, Order = order++, Note = "Elective. Patient asked for information."
                });

            // Correspondence.
            var dentist = data.Practitioners.First(x => x.Id == p.PractitionerId).Name;
            data.Letters.Add(new Letter
            {
                Id = NextId(), PatientId = p.Id, Kind = LetterKind.Welcome, Date = dates[0].AddDays(-9), PractitionerId = p.PractitionerId,
                Subject = "Welcome to Linnea Dental Atelier",
                Body = "Dear " + first + ",\n\nThank you for choosing our practice. Your first visit is reserved with " + dentist +
                       ". Please arrive ten minutes early; the garden room is open for tea.\n\nWith warm regards,\nThe Linnea team"
            });
            data.Letters.Add(new Letter
            {
                Id = NextId(), PatientId = p.Id, Kind = LetterKind.Recall, Date = lastExam.AddDays(-24), PractitionerId = 3,
                Subject = "Your routine examination is due",
                Body = "Dear " + first + ",\n\nIt has been a little while since we last saw you. We have set aside time for your routine examination and would be glad to welcome you back.\n\nKind regards,\nMaja Holm"
            });
            if (openCaries.Count + openFracture.Count > 0)
                data.Letters.Add(new Letter
                {
                    Id = NextId(), PatientId = p.Id, Kind = LetterKind.Estimate, Date = lastExam.AddDays(2), PractitionerId = p.PractitionerId,
                    Subject = "Summary of the options we discussed",
                    Body = "Dear " + first + ",\n\nFollowing your visit, this note summarises the items we talked through and their estimated fees. Nothing is booked until you are ready; the plan in your record shows each step.\n\nYours sincerely,\n" + dentist
                });
            if (openGap != 0)
                data.Letters.Add(new Letter
                {
                    Id = NextId(), PatientId = p.Id, Kind = LetterKind.Referral, Date = lastExam.AddDays(4), PractitionerId = p.PractitionerId,
                    Subject = "Internal referral to Dr Ingrid Aalto",
                    Body = "Dear Ingrid,\n\nI would be grateful for your opinion on the space at " + openGap + " for " + p.FullName +
                           ". Records and the panoramic view are in the file.\n\nThank you,\n" + dentist
                });
            if (examCount > 2)
                data.Letters.Add(new Letter
                {
                    Id = NextId(), PatientId = p.Id, Kind = LetterKind.Aftercare, Date = dates[^2].AddDays(rng.Next(14, 40)), PractitionerId = 2,
                    Subject = "After your visit",
                    Body = "Dear " + first + ",\n\nThank you for coming in. The area may feel a little different for a day or two. Please telephone the practice if anything concerns you.\n\nBest wishes,\nDr Emil Sørensen"
                });
        }

        // ── The appointment book: three weeks back, the current week, and three weeks ahead ──
        // Every visit belongs to somebody's story: an examination, a step of their plan, a review. Nobody is
        // dropped into the diary at random, so a patient has a handful of visits in these weeks, not dozens.
        var book = new Random(90210);
        var now = DateTime.Now;
        var lanes = new Dictionary<(int practitioner, DateTime day), List<Appointment>>();
        var patientDays = new HashSet<(int patient, DateTime day)>();

        DateTime? SlotOn(int practitioner, DateTime day, int minutes)
        {
            if (!lanes.TryGetValue((practitioner, day), out var lane)) lanes[(practitioner, day)] = lane = new List<Appointment>();
            var open = day.AddHours(AppState.DayStartHour);
            var close = day.AddHours(17);
            // Prefer a start on the hour or half hour; fall back to the quarters.
            foreach (var step in new[] { 30, 15 })
            {
                var slots = 9 * 60 / step;
                var from = book.Next(slots);
                for (var k = 0; k < slots; k++)
                {
                    var t = open.AddMinutes(step * ((from + k) % slots));
                    var end = t.AddMinutes(minutes);
                    if (end > close) continue;
                    if (t < day.AddHours(13) && end > day.AddHours(12)) continue; // the practice closes for lunch
                    if (lane.Any(a => a.Start < end && a.End > t)) continue;
                    return t;
                }
            }
            return null;
        }

        // An open day in the weeks ahead, inside the window.
        DateTime Ahead(int from, int to)
        {
            for (var tries = 0; tries < 24; tries++)
            {
                var day = today.AddDays(book.Next(from, to + 1));
                if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && day < windowEnd && !IsClosed(day)) return day;
            }
            return Weekday(today.AddDays(from));
        }

        Appointment Place(int patient, int practitioner, DateTime day, int minutes, AppointmentType type, string note, bool happened = false)
        {
            day = Weekday(day.Date);
            // Anything aimed past the window or at a holiday is spread over the open days instead of piling up after it.
            if (!happened && (day >= windowEnd || IsClosed(day))) day = Ahead(1, 18);
            for (var guard = 0; guard < 60; guard++, day = NextWeekday(day))
            {
                if (practitioner == 4 && day.DayOfWeek == DayOfWeek.Monday) continue; // the surgery list does not run on Mondays
                if (IsClosed(day) || patientDays.Contains((patient, day))) continue;
                if (SlotOn(practitioner, day, minutes) is not { } start) continue;
                var status = StatusFor(start, minutes, now, book);
                if (happened && start.AddMinutes(minutes) <= now) status = AppointmentStatus.Completed;
                var appt = new Appointment
                {
                    Id = NextId(), PatientId = patient, PractitionerId = practitioner, Start = start, Minutes = minutes,
                    Type = type, Status = status, Note = note
                };
                data.Appointments.Add(appt);
                lanes[(practitioner, day)].Add(appt);
                patientDays.Add((patient, day));
                return appt;
            }
            throw new InvalidOperationException("The diary has no room left.");
        }

        // Visits that the patient histories say happened inside the calendar window.
        foreach (var v in visitsInWindow)
        {
            if (v.day >= windowEnd || patientDays.Contains((v.patient, Weekday(v.day.Date)))) continue;
            Place(v.patient, v.practitioner, v.day, v.type == AppointmentType.Examination ? 30 : 60, v.type, v.note, happened: true);
        }

        // A day between two offsets from today that falls on an open weekday. Rolling again, rather than sliding a
        // weekend onto its neighbour, keeps Mondays and Fridays from carrying a double share.
        DateTime Around(int from, int to)
        {
            for (var tries = 0; tries < 24; tries++)
            {
                var day = today.AddDays(book.Next(from, to + 1));
                if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !IsClosed(day) && day >= windowStart && day < windowEnd) return day;
            }
            return Weekday(today.AddDays(from));
        }
        DateTime Behind(int from, int to) => Around(-to, -from);

        foreach (var it in itineraries)
        {
            var p = it.Patient;

            // A hygiene visit in the last weeks takes the place of the one still waiting in the plan.
            if (book.NextDouble() < 0.5)
            {
                pendingToSchedule.Remove(it.Hygiene);
                var visit = Place(p.Id, 3, Behind(1, 27), 45, AppointmentType.Hygiene, "Scale and polish", happened: true);
                if (visit.Status == AppointmentStatus.Completed)
                {
                    it.Hygiene.Status = ProcedureStatus.Completed;
                    it.Hygiene.Date = visit.Start;
                    it.Hygiene.AppointmentId = visit.Id;
                    it.Hygiene.Order = 90;
                }
            }

            // The next routine examination, once the last one is some months back.
            if ((today - it.LastExam).TotalDays > 105 && book.NextDouble() < 0.6)
                Place(p.Id, p.PractitionerId, Ahead(1, 20), 30, AppointmentType.Examination, "Routine examination");

            // A conversation about the plan, after the examination that produced it.
            if (book.NextDouble() < 0.3)
            {
                var day = it.LastExam >= windowStart ? it.LastExam.AddDays(book.Next(5, 13)) : Around(-26, 20);
                Place(p.Id, 1, day, 30, AppointmentType.Consultation, "Treatment discussion");
            }

            // Aligner reviews come round every three weeks for those wearing them.
            if (it.Age < 46 && p.Id % 8 == 3)
                for (var day = windowStart.AddDays(1 + book.Next(0, 14)); day < windowEnd; day = day.AddDays(21))
                    Place(p.Id, 4, day, 30, AppointmentType.Orthodontic, "Aligner review");

            if (it.OpenGap != 0 && book.NextDouble() < 0.55)
                Place(p.Id, 4, Around(-26, 20), 30, AppointmentType.Consultation, "Implant consultation · " + it.OpenGap);

            if (it.RootFilled != 0 && book.NextDouble() < 0.3)
                Place(p.Id, 2, Around(-26, 20), 30, AppointmentType.Endodontic, "Root filling review · " + it.RootFilled);

            // A third molar that has been talked about, for some of the younger patients.
            if (it.Wisdom != 0 && it.Age < 34 && book.NextDouble() < 0.4)
            {
                if (book.NextDouble() < 0.5)
                    Place(p.Id, 4, Around(-26, 20), 30, AppointmentType.Consultation, "Third molar assessment · " + it.Wisdom);
                else
                {
                    var removal = new Procedure
                    {
                        Id = NextId(), PatientId = p.Id, Kind = ProcedureKind.Extraction, Teeth = { it.Wisdom },
                        Cost = Labels.TypicalCost(ProcedureKind.Extraction), Status = ProcedureStatus.Proposed, PractitionerId = 4,
                        Order = 150, Note = "Removal discussed at the last examination."
                    };
                    data.Procedures.Add(removal);
                    pendingToSchedule.Add(removal);
                }
            }

            if (book.NextDouble() < 0.05)
                Place(p.Id, 1 + book.Next(2), Behind(0, 26), 30, AppointmentType.Emergency, "Same-day visit");
        }

        // Scheduled plan items get a real slot in the weeks ahead.
        foreach (var proc in pendingToSchedule)
        {
            var appt = Place(proc.PatientId, proc.PractitionerId, Ahead(1, 20), Labels.TypicalMinutes(proc.Kind), Labels.AppointmentFor(proc.Kind),
                Labels.Of(proc.Kind) + (proc.Teeth.Count > 0 ? " · " + string.Join(", ", proc.Teeth) : ""));
            if (appt.Status is AppointmentStatus.Completed or AppointmentStatus.NoShow or AppointmentStatus.Cancelled)
                appt.Status = AppointmentStatus.Confirmed;
            proc.AppointmentId = appt.Id;
            proc.Status = ProcedureStatus.Scheduled;
            proc.Date = appt.Start;
        }

        data.Appointments.Sort((x, y) => x.Start.CompareTo(y.Start));
        data.NextId = id;
        return data;
    }

    private static AppointmentStatus StatusFor(DateTime start, int minutes, DateTime now, Random rng)
    {
        var end = start.AddMinutes(minutes);
        if (end <= now)
        {
            var r = rng.NextDouble();
            return r < 0.04 ? AppointmentStatus.NoShow : r < 0.08 ? AppointmentStatus.Cancelled : AppointmentStatus.Completed;
        }
        if (start <= now) return AppointmentStatus.InChair;
        if (start.Date == now.Date) return (start - now).TotalMinutes < 50 ? AppointmentStatus.Arrived : AppointmentStatus.Confirmed;
        return rng.NextDouble() < 0.62 ? AppointmentStatus.Confirmed : AppointmentStatus.Booked;
    }

    private sealed record Itinerary(Patient Patient, int Age, DateTime LastExam, int OpenGap, Procedure Hygiene, int RootFilled, int Wisdom);

    /// <summary>The practice keeps the midwinter holidays.</summary>
    private static bool IsClosed(DateTime d) => (d.Month == 12 && d.Day is 24 or 25 or 26 or 31) || (d.Month == 1 && d.Day == 1);

    private static DateTime NextWeekday(DateTime d)
    {
        do d = d.AddDays(1); while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        return d;
    }

    /// <summary>A repeatable value from 0 to 1 for three small integers; far cheaper than seeding a generator per site.</summary>
    private static double Hash01(int a, int b, int c)
    {
        unchecked
        {
            var h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (double)0x1000000;
        }
    }

    private static string Ascii(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.ToLowerInvariant())
            sb.Append(ch switch
            {
                'å' or 'ä' => 'a',
                'ö' or 'ø' => 'o',
                'é' => 'e',
                _ => ch
            });
        return sb.ToString();
    }

    private static DateTime Weekday(DateTime d) => d.DayOfWeek switch
    {
        DayOfWeek.Saturday => d.AddDays(-1),
        DayOfWeek.Sunday => d.AddDays(1),
        _ => d
    };

    private static double Round5(double v) => Math.Round(v / 5) * 5;

    private static T Pick<T>(Random rng, params T[] options) => options[rng.Next(options.Length)];

    private static Surfaces PosteriorSurfaces(Random rng)
    {
        var r = rng.NextDouble();
        return r < 0.38 ? Surfaces.Occlusal
            : r < 0.58 ? Surfaces.Mesial | Surfaces.Occlusal
            : r < 0.78 ? Surfaces.Distal | Surfaces.Occlusal
            : r < 0.85 ? Surfaces.Mesial | Surfaces.Occlusal | Surfaces.Distal
            : r < 0.95 ? Surfaces.Buccal
            : Surfaces.Lingual;
    }

    private static Surfaces AnteriorSurfaces(Random rng)
    {
        var r = rng.NextDouble();
        return r < 0.4 ? Surfaces.Mesial : r < 0.8 ? Surfaces.Distal : r < 0.94 ? Surfaces.Buccal : Surfaces.Lingual;
    }
}
