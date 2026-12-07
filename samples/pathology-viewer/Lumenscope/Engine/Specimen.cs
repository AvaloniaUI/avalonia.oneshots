using System;
using System.Collections.Generic;
using Lumenscope.Engine.Tissues;

namespace Lumenscope.Engine;

/// <summary>A guided-tour stop: a structure to find by its compartment near a hint position.</summary>
public sealed record TourStop(string Title, string Caption, Compartment Target, float HintX, float HintY, double Magnification);

/// <summary>One glass slide in the collection. All data is invented for teaching; nothing derives from a patient.</summary>
public sealed class Specimen
{
    readonly Func<TissueModel> _factory;
    TissueModel? _model;

    public Specimen(string id, string name, string latin, string accession, string block, string note, string description,
        string marker, string markerNote, string labelHex, Func<TissueModel> factory, float homeX, float homeY, double homeMag,
        params TourStop[] tour)
    {
        Id = id; Name = name; Latin = latin; Accession = accession; Block = block; Note = note; Description = description;
        Marker = marker; MarkerNote = markerNote; LabelHex = labelHex; _factory = factory;
        HomeX = homeX; HomeY = homeY; HomeMagnification = homeMag; Tour = tour;
    }

    public string Id { get; }
    public string Name { get; }
    public string Latin { get; }
    public string Accession { get; }
    public string Block { get; }
    /// <summary>Handwritten note on the slide label.</summary>
    public string Note { get; }
    public string Description { get; }
    public string Marker { get; }
    public string MarkerNote { get; }
    public string LabelHex { get; }
    public float HomeX { get; }
    public float HomeY { get; }
    public double HomeMagnification { get; }
    public IReadOnlyList<TourStop> Tour { get; }

    public TissueModel Model => _model ??= _factory();
    public float Width => Model.Width;
    public float Height => Model.Height;

    /// <summary>Finds a point of the given compartment near a hint, then centres on that patch.</summary>
    public (float X, float Y) Locate(Compartment target, float hx, float hy)
    {
        var m = Model;
        for (float radius = 0f; radius <= 2400f; radius += 60f)
        {
            int steps = radius == 0f ? 1 : (int)(radius * 2f * MathF.PI / 60f);
            for (int i = 0; i < steps; i++)
            {
                float a = i * MathF.PI * 2f / steps;
                float x = hx + MathF.Cos(a) * radius, y = hy + MathF.Sin(a) * radius;
                if (Hit(m, target, x, y)) return Centre(m, target, x, y);
            }
        }
        return (hx, hy);
    }

    static bool Hit(TissueModel m, Compartment target, float x, float y)
    {
        var p = new Px { X = x, Y = y, Size = 1f, Focus = 0f, Detail = 1f };
        m.Sample(ref p, out var s);
        return s.Comp == target;
    }

    static (float, float) Centre(TissueModel m, Compartment target, float x, float y)
    {
        float sx = 0, sy = 0; int n = 0;
        for (int j = -8; j <= 8; j++)
        for (int i = -8; i <= 8; i++)
        {
            float px = x + i * 12f, py = y + j * 12f;
            if (Hit(m, target, px, py)) { sx += px; sy += py; n++; }
        }
        return n == 0 ? (x, y) : (sx / n, sy / n);
    }
}

public static class SpecimenCatalogue
{
    public static IReadOnlyList<Specimen> All { get; } = new[]
    {
        new Specimen("skin", "Thin skin with adnexa", "Cutis", "LS-24-0117", "A1",
            "rete ridges — lovely; follicle bulb mid-left",
            "A vertical section through skin: stratified squamous epidermis with a basket-weave stratum corneum, papillary and reticular dermis, hair follicles with sebaceous lobules and arrector pili, eccrine coils and the fat of the subcutis.",
            "Keratin-like marker", "An invented cytoplasmic marker that collects in keratinocytes and adnexal epithelium.",
            "#C9907E", () => new SkinTissue(), 4000f, 1500f, 2.2,
            new TourStop("Epidermis", "The surface is stratified squamous epithelium. Cells mature upward from the basal layer, flatten in the granular layer and end as the anucleate keratin of the stratum corneum.", Compartment.Epithelium, 3200f, 420f, 20),
            new TourStop("Hair follicle", "Follicles run obliquely into the dermis. Note the concentric sheaths around the hair shaft and the sebaceous lobules beside the upper third.", Compartment.Epithelium, 2200f, 1300f, 6),
            new TourStop("Sebaceous lobule", "Pale, bubbly cells packed with lipid. They release their whole content into the follicle canal.", Compartment.Adipose, 1300f, 700f, 20),
            new TourStop("Eccrine coil", "Clusters of small tubules deep in the dermis: secretory segments with pale cells, and narrower, darker ducts.", Compartment.Epithelium, 4000f, 2100f, 20),
            new TourStop("Subcutaneous fat", "Large empty-looking adipocytes, their lipid dissolved during processing, divided by thin fibrous septa.", Compartment.Adipose, 4000f, 2800f, 4)),

        new Specimen("liver", "Liver lobules", "Hepar", "LS-24-0233", "B2",
            "portal triads at the corners — count them",
            "Hepatic plates radiate from central veins between sinusoids. Portal tracts at the lobule corners carry a portal vein, a hepatic artery and bile ductules in a little connective tissue.",
            "Nuclear marker", "An invented nuclear marker present in a minority of hepatocyte nuclei, drawn from the model's own per-cell flags.",
            "#A9798A", () => new LiverTissue(), 3800f, 2800f, 2.0,
            new TourStop("Central vein", "Each lobule drains to a central vein. Plates of hepatocytes and the sinusoids between them radiate towards it like spokes.", Compartment.Space, 3800f, 2800f, 10),
            new TourStop("Portal tract", "The portal triad: a thin-walled portal vein, a small muscular artery and cuboidal bile ductules, set in collagen with a few lymphocytes.", Compartment.Stroma, 3400f, 2400f, 10),
            new TourStop("Hepatocytes", "Large polygonal cells with central round nuclei and prominent nucleoli. Some are binucleate.", Compartment.Parenchyma, 3600f, 2700f, 40)),

        new Specimen("lung", "Lung parenchyma", "Pulmo", "LS-24-0281", "C1",
            "check the bronchiole — goblet cells",
            "Thin alveolar septa enclose air spaces. Capillaries thread through the septa. A bronchiole with folded, ciliated epithelium runs beside its companion artery.",
            "Epithelial marker", "An invented marker that collects in airway and alveolar lining cells.",
            "#B88A96", () => new LungTissue(), 3800f, 2700f, 2.0,
            new TourStop("Alveoli", "Most of the lung is air space. The septa are only a few micrometres thick, with capillary red cells and flattened nuclei.", Compartment.Parenchyma, 3000f, 3400f, 10),
            new TourStop("Bronchiole", "A conducting airway: folded ciliated epithelium with scattered goblet cells, a band of smooth muscle and loose adventitia.", Compartment.Epithelium, 2300f, 1870f, 10),
            new TourStop("Pulmonary artery", "Arteries travel with the airways. The muscular media is the thick pink ring.", Compartment.Muscle, 2600f, 2400f, 10)),

        new Specimen("kidney", "Renal cortex", "Ren", "LS-24-0302", "D3",
            "glomeruli + medullary rays",
            "Renal corpuscles are scattered among convoluted tubules. Proximal tubules have bright cytoplasm and a brush border; distal tubules are paler with crowded nuclei. Medullary rays cross the cortex.",
            "Brush-border marker", "An invented marker for the proximal tubule brush border, taken directly from the tubule geometry.",
            "#9C7A8F", () => new KidneyTissue(), 3800f, 2500f, 2.0,
            new TourStop("Renal corpuscle", "A glomerular tuft of capillary loops inside Bowman's capsule. The clear crescent is Bowman's space.", Compartment.Glomerulus, 3000f, 2000f, 20),
            new TourStop("Proximal tubules", "Tall eosinophilic cells with a PAS-positive brush border and a narrow, fuzzy lumen.", Compartment.Epithelium, 3300f, 2200f, 40),
            new TourStop("Medullary ray", "Straight tubules and collecting ducts run in parallel here, cut along their length.", Compartment.Epithelium, 3800f, 1800f, 6)),

        new Specimen("intestine", "Small intestine", "Intestinum tenue", "LS-24-0345", "E1",
            "villi : crypts ≈ 3:1. Paneth cells at base!",
            "Jejunal wall from lumen to serosa: finger-like villi lined by enterocytes and goblet cells, crypts with Paneth cells, muscularis mucosae, submucosa with lymphoid aggregates, two coats of smooth muscle and the myenteric plexus.",
            "Proliferation-like marker", "An invented nuclear marker concentrated in crypt nuclei, as the model marks them.",
            "#C49A8A", () => new IntestineTissue(), 4000f, 1150f, 2.0,
            new TourStop("Villi", "Finger-like folds covered by columnar enterocytes with a brush border. The pale goblet cells secrete mucus.", Compartment.Epithelium, 3000f, 500f, 10),
            new TourStop("Crypts and Paneth cells", "Crypts dip down between the villi. At their bases, Paneth cells carry bright eosinophilic granules.", Compartment.Epithelium, 3000f, 1040f, 40),
            new TourStop("Lymphoid aggregate", "Dense lymphocytes in the submucosa, with a paler germinal centre.", Compartment.Lymphoid, 2700f, 1200f, 10),
            new TourStop("Myenteric plexus", "Between the two muscle coats lie small ganglia with large neurons.", Compartment.Neural, 3000f, 1950f, 20)),

        new Specimen("muscle", "Skeletal muscle", "Musculus skeletalis", "LS-24-0390", "F2",
            "x-section left, long. right — striations at 40×",
            "Skeletal muscle cut two ways. On the left, fascicles of polygonal fibres with peripheral nuclei, wrapped in perimysium. On the right, long fibres show cross-striations at high power.",
            "Membrane marker", "An invented marker that outlines the sarcolemma of each fibre.",
            "#B9826F", () => new MuscleTissue(), 3800f, 2300f, 2.0,
            new TourStop("Fascicles", "Bundles of fibres separated by perimysium, which carries the larger vessels.", Compartment.Stroma, 2000f, 2000f, 4),
            new TourStop("Peripheral nuclei", "In cross section each fibre is a polygon, with its nuclei pressed under the sarcolemma.", Compartment.Muscle, 2000f, 2000f, 20),
            new TourStop("Cross-striations", "Cut along their length, fibres show alternating A and I bands, about 2.5 µm apart.", Compartment.Muscle, 5500f, 2000f, 40)),

        new Specimen("cerebellum", "Cerebellar cortex", "Cerebellum", "LS-24-0412", "G1",
            "Purkinje row — look at the dendrites",
            "Cerebellar folia around a branching core of white matter. Each folium has a dense granular layer, a single row of Purkinje cells and a pale molecular layer under the pia.",
            "Neuronal marker", "An invented marker strongest in Purkinje cells and the molecular layer.",
            "#8E7590", () => new CerebellumTissue(), 3600f, 3300f, 1.6,
            new TourStop("Folia", "The cortex folds into leaf-like folia around branching white matter, the arbor vitae.", Compartment.WhiteMatter, 3600f, 3600f, 2),
            new TourStop("Granular layer", "Densely packed small granule cells with pale glomeruli between them.", Compartment.Neural, 3000f, 3200f, 20),
            new TourStop("Purkinje cells", "Large flask-shaped neurons in a single row. Their dendrites branch out into the molecular layer.", Compartment.Neural, 2500f, 2600f, 40)),
    };

    public static Specimen Get(string id)
    {
        foreach (var s in All) if (s.Id == id) return s;
        return All[0];
    }
}
