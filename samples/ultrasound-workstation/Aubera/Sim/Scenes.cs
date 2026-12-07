using System;
using static Aubera.Sim.SceneBuilder;

namespace Aubera.Sim;

/// <summary>
/// The five synthetic anatomical environments. Coordinates are centimetres:
/// x across the body, y towards the feet, z into the body from the skin.
/// Later primitives are painted over earlier ones.
/// </summary>
public static class Scenes
{
    const uint Artery = 0xAAFF6F61, Vein = 0xAA8C92E6, Organ = 0x55CDBBDA, Gland = 0x88DDA9BA,
        Bone = 0x77EDE6DA, Gas = 0x2EFFFFFF, Muscle = 0x77C97F8A, Fluid = 0x8872C6D8;

    public static Scene Create(string key) => key switch
    {
        "cardiac" => Cardiac(),
        "abdominal" => Abdominal(),
        "vascular" => Vascular(),
        "msk" => Msk(),
        _ => Thyroid(),
    };

    static float Smooth(float q) => q <= 0 ? 0 : q >= 1 ? 1 : q * q * (3 - 2 * q);

    // ───────────────────────────────────────── Vascular: right carotid bifurcation
    static Scene Vascular()
    {
        var b = new SceneBuilder();
        int skin = b.Mat(-18), fat = b.Mat(-44, 0.9f, TexKind.Mottled, 0.7f, 7f);
        int musc = b.Mat(-40, 1.05f, TexKind.Fibre, 0.5f, 30f, 0, 1, septa: 0.42f);
        int deep = b.Mat(-35, 1f, TexKind.Mottled, 0.55f, 9f);
        int blood = b.Mat(-76, 0.35f), wallA = b.Mat(-10), wallV = b.Mat(-21);
        int thy = b.Mat(-25, 1f, TexKind.Mottled, 0.14f, 12f), cap = b.Mat(-14);
        int bone = b.Mat(-80, 16f), cortex = b.Mat(-2, 16f), plaque = b.Mat(-6, 9f);
        int gas = b.Mat(-5, 12f, reverb: 0.8f);

        b.Layer(0f, skin, line: 0.05f, lineDb: -8);
        b.Layer(0.14f, fat, amp: 0.03f);
        b.Layer(0.45f, musc, amp: 0.07f, line: 0.035f, lineDb: -13);
        b.Layer(1.25f, deep, amp: 0.11f, line: 0.04f, lineDb: -12);

        var spine = b.Tube("Cervical spine", 0.9f, -6.5f, 3.9f, 0.9f, 6.5f, 3.9f, 1.4f, 0.8f, bone, cortex, 0.1f, Bone);
        spine.AmpW = 0.14f; spine.K = 3.6f;
        b.Ell("Thyroid lobe", 2.6f, 1.6f, 1.95f, 1.0f, 2.5f, 0.85f, thy, cap, 0.05f, map: Gland);
        b.Tube("Trachea", 4.5f, -6.5f, 2.55f, 4.5f, 6.5f, 2.55f, 1.0f, 1.0f, gas, cap, 0.09f, Gas);
        var ijv = Flow(b.Tube("Internal jugular vein", -1.0f, -6.5f, 1.3f, -1.0f, 6.5f, 1.3f, 0.62f, 0.36f, blood, wallV, 0.09f, Vein), 2, 27);
        var ica = Flow(b.Tube("Internal carotid", 0.1f, -1.5f, 2.0f, -0.95f, -6.5f, 2.55f, 0.27f, 0.27f, blood, wallA, 0.2f, Artery), 1, 72, 0.36f);
        var eca = Flow(b.Tube("External carotid", 0.25f, -1.5f, 1.9f, 1.3f, -6.5f, 1.5f, 0.2f, 0.2f, blood, wallA, 0.22f, Artery), 1, 92, 0.07f);
        var cca = Flow(b.Tube("Common carotid", 0.15f, 6.5f, 1.95f, 0.15f, -1.0f, 1.95f, 0.33f, 0.33f, blood, wallA, 0.2f, Artery), 1, 88, 0.24f);
        var bulb = Flow(b.Ell("Carotid bulb", 0.15f, -1.3f, 1.95f, 0.43f, 0.95f, 0.42f, blood, wallA, 0.13f), 1, 60, 0.2f, 0, -1, 0);
        b.Ell("Plaque", 0.15f, -1.25f, 2.27f, 0.3f, 0.55f, 0.11f, plaque);

        b.Mark(new float[] { -5, -5.6f, -2, -6.3f, 2, -5.9f, 5, -4.6f }, weight: 1.4f);          // jaw
        b.Mark(new float[] { -5, 6.0f, 0, 5.3f, 5, 6.2f }, weight: 1.4f);                        // clavicle
        b.Mark(new float[] { -4.5f, -5.5f, -3.7f, 0, -4.7f, 5.8f });                             // side of the neck
        b.Mark(new float[] { -2.6f, -5.4f, -1.2f, 0, 1.4f, 5.2f, 3.0f, 5.4f, 0.6f, 0, -1.0f, -5.6f }, closed: true, dotted: true); // sternomastoid

        return b.Build("vascular", "Right carotid", "Neck · anterolateral", -5, 5, -6, 6, 64, 14, (s, t) =>
        {
            float p = s.Pulse;
            cca.Scale(1 + 0.07f * p, 1, 1 + 0.07f * p);
            ica.Scale(1 + 0.06f * p, 1, 1 + 0.06f * p);
            eca.Scale(1 + 0.05f * p, 1, 1 + 0.05f * p);
            bulb.Scale(1 + 0.05f * p, 1, 1 + 0.05f * p);
            float rs = 0.5f + 0.5f * MathF.Sin(s.Resp * 6.2832f);
            ijv.Scale(1 + 0.05f * rs, 1, 0.7f + 0.38f * rs - 0.07f * p);
        });
    }

    // ───────────────────────────────────────── Thyroid: anterior neck
    static Scene Thyroid()
    {
        var b = new SceneBuilder();
        int skin = b.Mat(-18), fat = b.Mat(-43, 0.9f, TexKind.Mottled, 0.6f, 8f);
        int strap = b.Mat(-41, 1.05f, TexKind.Fibre, 0.45f, 32f, 0, 1, septa: 0.36f);
        int deep = b.Mat(-36, 1f, TexKind.Mottled, 0.5f, 9f);
        int thy = b.Mat(-24, 1f, TexKind.Mottled, 0.13f, 14f), cap = b.Mat(-13);
        int blood = b.Mat(-76, 0.35f), wallA = b.Mat(-10), wallV = b.Mat(-21);
        int gas = b.Mat(-4, 12f, reverb: 0.85f), cart = b.Mat(-47, 1.1f), air = b.Mat(-3, 12f);
        int bone = b.Mat(-80, 16f), cortex = b.Mat(-2, 16f);
        int cyst = b.Mat(-84, 0f), nod = b.Mat(-38, 1.1f, TexKind.Mottled, 0.3f, 16f), halo = b.Mat(-50);
        int oesW = b.Mat(-38), oesC = b.Mat(-15, 2f, TexKind.Mottled, 0.5f, 20f);
        int longus = b.Mat(-42, 1.05f, TexKind.Fibre, 0.4f, 28f, 0, 1, septa: 0.25f);

        b.Layer(0f, skin, line: 0.05f, lineDb: -8);
        b.Layer(0.13f, fat, amp: 0.025f);
        b.Layer(0.34f, strap, amp: 0.05f, line: 0.03f, lineDb: -13);
        b.Layer(0.82f, deep, amp: 0.08f, line: 0.035f, lineDb: -13);

        var vert = b.Tube("Vertebral body", 0, -6, 4.7f, 0, 6, 4.7f, 2.0f, 0.95f, bone, cortex, 0.1f, Bone);
        vert.AmpW = 0.12f; vert.K = 3.2f;
        b.Tube("Longus colli R", -1.95f, -6, 3.45f, -1.95f, 6, 3.45f, 1.0f, 0.42f, longus, cap, 0.05f).WallSpec = 0.4f;
        b.Tube("Longus colli L", 1.95f, -6, 3.45f, 1.95f, 6, 3.45f, 1.0f, 0.42f, longus, cap, 0.05f).WallSpec = 0.4f;
        b.Tube("Sternomastoid R", -4.1f, -6, 0.98f, -4.1f, 6, 0.98f, 1.5f, 0.42f, strap, cap, 0.06f, Muscle).WallSpec = 0.45f;
        b.Tube("Sternomastoid L", 4.1f, -6, 0.98f, 4.1f, 6, 0.98f, 1.5f, 0.42f, strap, cap, 0.06f, Muscle).WallSpec = 0.45f;
        var ccaR = Flow(b.Tube("Carotid R", -3.1f, 6, 2.1f, -3.1f, -6, 2.1f, 0.34f, 0.34f, blood, wallA, 0.2f, Artery), 1, 86, 0.24f);
        var ccaL = Flow(b.Tube("Carotid L", 3.1f, 6, 2.1f, 3.1f, -6, 2.1f, 0.34f, 0.34f, blood, wallA, 0.2f, Artery), 1, 86, 0.24f);
        var ijvR = Flow(b.Tube("Jugular R", -4.05f, -6, 1.75f, -4.05f, 6, 1.75f, 0.6f, 0.36f, blood, wallV, 0.09f, Vein), 2, 25);
        var ijvL = Flow(b.Tube("Jugular L", 4.05f, -6, 1.75f, 4.05f, 6, 1.75f, 0.56f, 0.33f, blood, wallV, 0.09f, Vein), 2, 25);
        var oes = b.Tube("Oesophagus", 1.4f, -6, 3.1f, 1.4f, 6, 3.1f, 0.42f, 0.3f, oesC, oesW, 0.45f);
        var lobeR = b.Ell("Right lobe", -1.85f, 0.2f, 1.8f, 1.0f, 2.6f, 0.9f, thy, cap, 0.045f, map: Gland);
        var lobeL = b.Ell("Left lobe", 1.85f, 0.1f, 1.8f, 0.95f, 2.5f, 0.88f, thy, cap, 0.045f, map: Gland);
        var isth = b.Ell("Isthmus", 0, 0.4f, 1.1f, 1.3f, 0.9f, 0.2f, thy, map: Gland);
        var cystP = b.Ell("Colloid cyst", -1.95f, -0.7f, 1.75f, 0.34f, 0.4f, 0.3f, cyst, cap, 0.12f, map: Fluid);
        var nodP = b.Ell("Nodule", 1.8f, 0.9f, 1.85f, 0.46f, 0.55f, 0.4f, nod, halo, 0.2f, map: 0x99B79AC4);
        var trC = b.Tube("Tracheal ring", 0, -6, 2.42f, 0, 6, 2.42f, 1.08f, 1.08f, cart);
        var trA = b.Tube("Trachea", 0, -6, 2.42f, 0, 6, 2.42f, 0.93f, 0.93f, gas, air, 0.09f, Gas);

        b.Mark(new float[] { -5.5f, -4.6f, -2.5f, -5.4f, 0, -5.0f, 2.5f, -5.4f, 5.5f, -4.6f }, weight: 1.4f);   // jaw
        b.Mark(new float[] { -5.5f, 4.9f, -1.2f, 4.3f, 0, 4.9f, 1.2f, 4.3f, 5.5f, 4.9f }, weight: 1.4f);        // clavicles and notch
        b.Mark(new float[] { -5.0f, -4.4f, -4.4f, 0, -5.2f, 4.6f });
        b.Mark(new float[] { 5.0f, -4.4f, 4.4f, 0, 5.2f, 4.6f });
        b.Mark(new float[] { -0.7f, -3.4f, 0, -2.6f, 0.7f, -3.4f }, dotted: true);                            // laryngeal prominence

        return b.Build("thyroid", "Thyroid", "Neck · anterior", -5.5f, 5.5f, -5, 5, 62, 13, (s, t) =>
        {
            float p = s.Pulse;
            ccaR.Scale(1 + 0.07f * p, 1, 1 + 0.07f * p);
            ccaL.Scale(1 + 0.07f * p, 1, 1 + 0.07f * p);
            float rs = 0.5f + 0.5f * MathF.Sin(s.Resp * 6.2832f);
            ijvR.Scale(1, 1, 0.72f + 0.34f * rs);
            ijvL.Scale(1, 1, 0.72f + 0.34f * rs);
            // an occasional swallow lifts the gland and the airway towards the jaw
            double cyc = t % 9.5;
            float sw = cyc < 1.5 ? MathF.Sin((float)(cyc / 1.5) * MathF.PI) : 0f;
            sw *= sw; s.Custom = sw;
            float dy = -1.15f * sw, dz = -0.05f * sw;
            lobeR.Move(0, dy, dz); lobeL.Move(0, dy, dz); isth.Move(0, dy, dz);
            cystP.Move(0, dy, dz); nodP.Move(0, dy, dz);
            trC.Move(0, dy, dz); trA.Move(0, dy, dz); oes.Move(0, dy * 0.7f, 0);
        });
    }

    // ───────────────────────────────────────── MSK: shoulder, supraspinatus tendon
    static Scene Msk()
    {
        var b = new SceneBuilder();
        int skin = b.Mat(-18), fat = b.Mat(-44, 0.9f, TexKind.Mottled, 0.7f, 7f);
        int delt = b.Mat(-41, 1.05f, TexKind.Fibre, 0.5f, 26f, 1, 0, septa: 0.5f);
        int deepM = b.Mat(-43, 1.1f, TexKind.Fibre, 0.45f, 24f, 1, 0, septa: 0.3f);
        int tendon = b.Mat(-21, 1f, TexKind.Fibre, 0.38f, 36f, 1, 0, septa: 0.22f, aniso: 0.82f);
        int bursa = b.Mat(-62, 0.7f), peri = b.Mat(-13);
        int cartl = b.Mat(-68, 0.9f), cortex = b.Mat(-1, 16f), bone = b.Mat(-82, 16f);

        b.Layer(0f, skin, line: 0.05f, lineDb: -8);
        b.Layer(0.15f, fat, amp: 0.04f);
        b.Layer(0.55f, delt, amp: 0.08f, line: 0.035f, lineDb: -12);
        b.Layer(3.4f, deepM, amp: 0.2f, line: 0.04f, lineDb: -15);

        var bur = b.Ell("Subdeltoid bursa", -1.0f, 0, 4.35f, 3.12f, 3.5f, 3.17f, bursa, peri, 0.013f);
        var ten = b.Ell("Supraspinatus tendon", -1.0f, 0, 4.35f, 3.04f, 3.42f, 3.09f, tendon, map: 0x88E6D2A8);
        var car = b.Ell("Cartilage", -0.6f, 0, 4.3f, 2.6f, 2.6f, 2.6f, cartl);
        var head = b.Ell("Humeral head", -0.6f, 0, 4.3f, 2.47f, 2.47f, 2.47f, bone, cortex, 0.035f, map: Bone);
        var tub = b.Ell("Greater tuberosity", 2.35f, 0, 3.95f, 1.25f, 2.8f, 1.55f, bone, cortex, 0.06f, map: Bone);
        b.Ell("Acromion", -4.7f, 0, 1.55f, 1.7f, 2.4f, 0.6f, bone, cortex, 0.1f, map: Bone);

        b.Mark(new float[] { -5.5f, -3.0f, -2.5f, -4.1f, 1.5f, -3.8f, 4.4f, -2.0f, 5.3f, 1.0f, 5.5f, 4.5f }, weight: 1.4f);  // shoulder contour
        b.Mark(new float[] { -5.5f, 3.4f, -2.0f, 3.9f, 1.6f, 3.6f, 3.4f, 4.5f });
        b.Mark(new float[] { -5.5f, -1.6f, -3.6f, -2.2f, -3.0f, 0, -3.6f, 2.2f, -5.5f, 1.8f }, dotted: true);                // acromion edge

        return b.Build("msk", "Shoulder", "Supraspinatus · long axis", -5.5f, 5.5f, -4.5f, 4.5f, 68, 14, (s, t) =>
        {
            // slow passive rotation of the arm: the cuff glides under the still deltoid
            float c = MathF.Sin((float)(t * 2 * Math.PI / 5.2));
            s.Custom = c;
            float dx = 0.42f * c, dz = 0.03f * c * c;
            bur.Move(dx * 0.5f, 0, dz); ten.Move(dx, 0, dz); car.Move(dx, 0, dz); head.Move(dx, 0, dz); tub.Move(dx, 0, dz);
        });
    }

    // ───────────────────────────────────────── Abdominal: right upper quadrant
    static Scene Abdominal()
    {
        var b = new SceneBuilder();
        int skin = b.Mat(-18), fat = b.Mat(-45, 0.9f, TexKind.Mottled, 0.7f, 5f);
        int musc = b.Mat(-41, 1.05f, TexKind.Fibre, 0.45f, 16f, 0, 1, septa: 0.35f);
        int bowel = b.Mat(-34, 1.2f, TexKind.Mottled, 0.85f, 6f);
        int liver = b.Mat(-31, 1f, TexKind.Mottled, 0.2f, 10f), capsule = b.Mat(-12), dia = b.Mat(-5);
        int blood = b.Mat(-76, 0.45f), portW = b.Mat(-9), wallA = b.Mat(-10), wallV = b.Mat(-22);
        int bile = b.Mat(-86, 0f), gbW = b.Mat(-12), stone = b.Mat(-3, 14f), stoneIn = b.Mat(-82, 14f);
        int cortexK = b.Mat(-37, 1f, TexKind.Mottled, 0.14f, 12f), sinus = b.Mat(-15, 1.25f, TexKind.Mottled, 0.5f, 14f), pyr = b.Mat(-48);
        int bone = b.Mat(-82, 16f), cortex = b.Mat(-2, 16f), gas = b.Mat(-4, 12f, reverb: 0.9f);

        b.Layer(0f, skin, line: 0.08f, lineDb: -8);
        b.Layer(0.22f, fat, amp: 0.1f, k: 3f);
        b.Layer(1.45f, musc, amp: 0.1f, line: 0.05f, lineDb: -13);
        b.Layer(2.25f, bowel, amp: 0.1f, line: 0.06f, lineDb: -10);

        var spine = b.Tube("Spine", 5.2f, -10, 12.0f, 5.2f, 10, 12.0f, 2.2f, 1.6f, bone, cortex, 0.07f, Bone);
        spine.AmpW = 0.2f; spine.K = 2.2f;
        b.Ell("Bowel gas", 9.2f, 3.5f, 4.3f, 2.2f, 3.0f, 1.2f, gas, map: Gas);
        b.Ell("Bowel gas", 4.6f, 7.2f, 3.8f, 2.4f, 1.5f, 0.9f, gas, map: Gas);
        var lung = b.Ell("Lung base", -2.5f, -14.6f, 7f, 11f, 6f, 9f, gas, map: Gas);
        var diaP = b.Ell("Diaphragm", -2.5f, -2.5f, 7.2f, 8.86f, 6.86f, 5.06f, liver, dia, 0.035f, shell: true);
        var liv = b.Ell("Liver", -2.5f, -2.5f, 7.2f, 8.6f, 6.6f, 4.8f, liver, capsule, 0.012f, map: Organ);
        var mhv = Flow(b.Tube("Middle hepatic vein", -4.5f, -0.5f, 5.6f, 3.3f, -6.2f, 8.4f, 0.28f, 0.28f, blood), 2, 24);
        mhv.Taper = 0.9f;
        var rhv = Flow(b.Tube("Right hepatic vein", -8.0f, -2.0f, 7.0f, 3.2f, -6.4f, 8.7f, 0.3f, 0.3f, blood), 2, 24);
        rhv.Taper = 0.8f;
        var pv = Flow(b.Tube("Portal vein", 2.2f, 1.2f, 7.6f, -5.8f, -1.8f, 6.4f, 0.56f, 0.56f, blood, portW, 0.2f, Vein), 2, 19);
        pv.Taper = -0.5f;
        var pvb = Flow(b.Tube("Portal branch", -2.2f, -0.1f, 7.0f, -5.5f, -5.0f, 5.2f, 0.3f, 0.3f, blood, portW, 0.24f), 2, 15);
        pvb.Taper = -0.4f;
        var gb = Rotate(b.Ell("Gallbladder", -0.8f, 2.4f, 5.4f, 1.25f, 3.1f, 1.2f, bile, gbW, 0.07f, map: Fluid), 20);
        var st = b.Ell("Gallstone", -0.6f, 3.0f, 6.12f, 0.5f, 0.55f, 0.33f, stoneIn, stone, 0.4f);
        var kid = Rotate(b.Ell("Right kidney", -3.6f, 4.3f, 8.7f, 2.5f, 5.0f, 2.2f, cortexK, capsule, 0.04f, map: 0x88C9938F), -12);
        var py = new[]
        {
            b.Ell("Pyramid", -5.0f, 2.3f, 8.6f, 0.55f, 0.62f, 0.5f, pyr), b.Ell("Pyramid", -5.25f, 4.4f, 8.7f, 0.55f, 0.62f, 0.5f, pyr),
            b.Ell("Pyramid", -4.6f, 6.5f, 8.7f, 0.55f, 0.62f, 0.5f, pyr), b.Ell("Pyramid", -2.3f, 2.5f, 8.8f, 0.5f, 0.6f, 0.5f, pyr),
            b.Ell("Pyramid", -1.9f, 6.2f, 8.8f, 0.5f, 0.6f, 0.5f, pyr),
        };
        var sin = Rotate(b.Ell("Renal sinus", -3.45f, 4.3f, 8.7f, 1.15f, 3.2f, 0.95f, sinus), -12);
        var ivc = Flow(b.Tube("Inferior vena cava", 3.4f, 10, 9.0f, 3.4f, -10, 9.0f, 1.15f, 0.78f, blood, wallV, 0.08f, Vein), 2, 34);
        var ao = Flow(b.Tube("Aorta", 6.5f, -10, 9.4f, 6.5f, 10, 9.4f, 1.0f, 1.0f, blood, wallA, 0.13f, Artery), 1, 96, 0.08f);
        foreach (float ry in new[] { -5.7f, -8.0f, -10.3f })
            b.Tube("Rib", -12, ry, 1.85f, 4.2f, ry + 1.4f, 1.85f, 0.6f, 0.3f, bone, cortex, 0.3f, Bone);

        b.Mark(new float[] { 5.2f, -8.6f, 1.0f, -5.6f, -5.0f, -1.6f, -11, 0.4f }, weight: 1.5f);     // right costal margin
        b.Mark(new float[] { 5.2f, -8.6f, 8.2f, -6.4f, 11, -4.2f }, weight: 1.5f);                  // left costal margin
        b.Mark(new float[] { 5.2f, -8.4f, 5.2f, 10 }, dotted: true);                               // midline
        b.Mark(new float[] { 4.9f, 7.6f, 5.2f, 7.3f, 5.5f, 7.6f, 5.2f, 7.9f }, closed: true);      // umbilicus

        return b.Build("abdominal", "Right upper quadrant", "Abdomen · subcostal", -11, 11, -10, 10, 70, 15, (s, t) =>
        {
            float insp = 0.5f - 0.5f * MathF.Cos(s.Resp * 6.2832f);
            float sh = 1.5f * insp;
            lung.Move(0, sh, 0); diaP.Move(0, sh, 0); liv.Move(0, sh, 0);
            mhv.SetAxis(-4.5f, -0.5f + sh, 5.6f, 3.3f, -6.2f + sh * 0.5f, 8.4f);
            rhv.SetAxis(-8.0f, -2.0f + sh, 7.0f, 3.2f, -6.4f + sh * 0.5f, 8.7f);
            pv.SetAxis(2.2f, 1.2f + sh * 0.6f, 7.6f, -5.8f, -1.8f + sh, 6.4f);
            pvb.SetAxis(-2.2f, -0.1f + sh, 7.0f, -5.5f, -5.0f + sh, 5.2f);
            gb.Move(0, sh, 0); st.Move(0, sh, 0);
            float ks = 0.95f * insp;
            kid.Move(0, ks, 0); sin.Move(0, ks, 0);
            foreach (var p in py) p.Move(0, ks, 0);
            ivc.Scale(1 + 0.04f * insp, 1, 1 - 0.42f * insp);
            float ap = s.Pulse;
            ao.Scale(1 + 0.06f * ap, 1, 1 + 0.06f * ap);
        });
    }

    // ───────────────────────────────────────── Cardiac: apical window
    static Scene Cardiac()
    {
        var b = new SceneBuilder();
        int skin = b.Mat(-18), fat = b.Mat(-44, 0.9f, TexKind.Mottled, 0.6f, 6f);
        int musc = b.Mat(-41, 1.05f, TexKind.Fibre, 0.45f, 18f, 1, 0, septa: 0.3f);
        int lung = b.Mat(-4, 12f, reverb: 0.85f);
        int medi = b.Mat(-31, 1.1f, TexKind.Mottled, 0.45f, 6f), peri = b.Mat(-7);
        int myo = b.Mat(-34, 1f, TexKind.Mottled, 0.22f, 9f), endo = b.Mat(-19);
        int blood = b.Mat(-78, 0.55f), leaf = b.Mat(-8), wallA = b.Mat(-12);
        int bone = b.Mat(-82, 16f), cortex = b.Mat(-2, 16f);

        b.Layer(0f, skin, line: 0.08f, lineDb: -8);
        b.Layer(0.2f, fat, amp: 0.06f, k: 3f);
        b.Layer(0.75f, musc, amp: 0.05f, line: 0.04f, lineDb: -13);
        b.Layer(1.36f, lung, line: 0.07f, lineDb: -5);

        var sac = b.Ell("Pericardium", 0, 0, 8.7f, 6.6f, 5.6f, 7.25f, medi, peri, 0.02f);
        var rvW = b.Ell("Right ventricular wall", -2.1f, 0, 6.6f, 2.35f, 2.6f, 4.3f, myo, map: Muscle);
        var lvW = b.Ell("Left ventricular wall", 1.9f, 0, 6.2f, 2.95f, 2.9f, 4.7f, myo, map: Muscle);
        var laW = b.Ell("Left atrial wall", 2.1f, 0, 12.5f, 2.45f, 2.45f, 2.45f, myo);
        var raW = b.Ell("Right atrial wall", -2.3f, 0, 12.3f, 2.35f, 2.4f, 2.4f, myo);
        var rv = b.Ell("Right ventricle", -2.25f, 0, 6.9f, 1.4f, 1.9f, 3.3f, blood, endo, 0.05f, map: 0x66FF6F61);
        var lv = b.Ell("Left ventricle", 2.05f, 0, 6.4f, 1.9f, 1.9f, 3.8f, blood, endo, 0.04f, map: 0x66FF6F61);
        var la = b.Ell("Left atrium", 2.1f, 0, 12.6f, 2.1f, 2.1f, 2.05f, blood, endo, 0.04f);
        var ra = b.Ell("Right atrium", -2.3f, 0, 12.4f, 2.0f, 2.05f, 2.0f, blood, endo, 0.04f);
        var mo = b.Tube("Mitral orifice", 2.05f, 0, 9.7f, 2.05f, 0, 10.9f, 1.05f, 1.05f, blood);
        var to = b.Tube("Tricuspid orifice", -2.25f, 0, 9.85f, -2.25f, 0, 10.8f, 0.95f, 0.95f, blood);
        var aor = Flow(b.Tube("Aortic root", 0.55f, -1.5f, 8.6f, -0.3f, -3.2f, 13.5f, 1.05f, 1.05f, blood, wallA, 0.14f, Artery), 4, 112);
        var mi = Flow(b.Ell("Mitral inflow", 2.05f, 0, 8.2f, 0.85f, 0.9f, 2.2f, blood), 3, 86, 0, 0, 0, -1);
        var ti = Flow(b.Ell("Tricuspid inflow", -2.25f, 0, 8.5f, 0.7f, 0.8f, 1.9f, blood), 3, 56, 0, 0, 0, -1);
        var ot = Flow(b.Ell("Outflow tract", 0.9f, -0.7f, 7.6f, 0.6f, 0.8f, 2.0f, blood), 4, 96, 0, -0.15f, -0.3f, 0.94f);
        var pm1 = b.Ell("Papillary muscle", 1.05f, -0.9f, 6.2f, 0.32f, 0.35f, 1.1f, myo);
        var pm2 = b.Ell("Papillary muscle", 3.2f, 0.9f, 6.6f, 0.32f, 0.35f, 1.1f, myo);
        var amvl = b.Tube("Anterior mitral leaflet", 1.0f, 0, 10.2f, 2.2f, 0, 9.75f, 0.95f, 0.075f, leaf);
        var pmvl = b.Tube("Posterior mitral leaflet", 3.1f, 0, 10.2f, 2.25f, 0, 9.75f, 0.95f, 0.075f, leaf);
        var tv1 = b.Tube("Tricuspid leaflet", -3.2f, 0, 10.0f, -2.3f, 0, 9.6f, 0.9f, 0.07f, leaf);
        var tv2 = b.Tube("Tricuspid leaflet", -1.3f, 0, 10.0f, -2.25f, 0, 9.6f, 0.9f, 0.07f, leaf);
        amvl.PlateY = pmvl.PlateY = tv1.PlateY = tv2.PlateY = true;
        b.Tube("Rib", -7, -1.75f, 1.02f, 7, -1.5f, 1.02f, 0.62f, 0.3f, bone, cortex, 0.3f, Bone);
        b.Tube("Rib", -7, 1.75f, 1.02f, 7, 2.0f, 1.02f, 0.62f, 0.3f, bone, cortex, 0.3f, Bone);
        b.Tube("Rib", -7, -5.1f, 1.02f, 7, -4.8f, 1.02f, 0.62f, 0.3f, bone, cortex, 0.3f, Bone);
        b.Tube("Rib", -7, 5.1f, 1.02f, 7, 5.4f, 1.02f, 0.62f, 0.3f, bone, cortex, 0.3f, Bone);

        b.Mark(new float[] { -6.6f, -5.5f, -6.3f, 0, -6.6f, 5.5f }, dotted: true);                 // sternal edge
        b.Mark(new float[] { -4.5f, -3.4f, -1.5f, -4.4f, 2.5f, -4.2f, 5.6f, -2.4f, 6.3f, 0.6f, 4.8f, 3.4f, 1.0f, 4.4f, -3.0f, 4.0f, -5.0f, 1.2f }, closed: true); // cardiac silhouette

        return b.Build("cardiac", "Heart", "Apical four-chamber", -7, 7, -5.5f, 5.5f, 68, 15, (s, t) =>
        {
            float ph = s.Cardiac;
            float c = ph < 0.02f ? 0 : ph < 0.30f ? Smooth((ph - 0.02f) / 0.28f) : ph < 0.36f ? 1 : 1 - Smooth((ph - 0.36f) / 0.16f);
            float kick = MathF.Exp(-(ph - 0.92f) * (ph - 0.92f) / 0.0012f);
            s.Custom = c;
            float ann = 0.9f * c;                         // descent of the atrioventricular plane towards the apex
            lv.Scale(1 - 0.27f * c + 0.03f * kick, 1 - 0.27f * c + 0.03f * kick, 1 - 0.13f * c); lv.Move(0, 0, -0.32f * c);
            rv.Scale(1 - 0.2f * c, 1 - 0.18f * c, 1 - 0.12f * c); rv.Move(0.08f * c, 0, -0.3f * c);
            lvW.Scale(1 - 0.06f * c, 1 - 0.06f * c, 1 - 0.05f * c); lvW.Move(0, 0, -0.12f * c);
            rvW.Scale(1 - 0.06f * c, 1 - 0.05f * c, 1 - 0.05f * c); rvW.Move(0.05f * c, 0, -0.12f * c);
            float ag = 1 + 0.11f * c - 0.1f * kick;
            la.Scale(ag, ag, ag); ra.Scale(ag, ag, ag);
            la.Move(0, 0, -0.5f * c); ra.Move(0, 0, -0.5f * c); laW.Move(0, 0, -0.45f * c); raW.Move(0, 0, -0.45f * c);
            laW.Scale(1 + 0.08f * c, 1 + 0.08f * c, 1 + 0.08f * c); raW.Scale(1 + 0.08f * c, 1 + 0.08f * c, 1 + 0.08f * c);
            pm1.Move(0.25f * c, 0.1f * c, -0.2f * c); pm2.Move(-0.3f * c, -0.1f * c, -0.2f * c);
            sac.Move(0.04f * MathF.Sin(s.Resp * 6.2832f), 0, -0.05f * c);

            // valve opening: closed in systole, wide in early filling, half shut in diastasis, reopened by the atrial kick
            float o;
            if (ph < 0.40f) o = 0;
            else if (ph < 0.47f) o = Smooth((ph - 0.40f) / 0.07f);
            else if (ph < 0.56f) o = 1;
            else if (ph < 0.68f) o = 1 - 0.62f * Smooth((ph - 0.56f) / 0.12f);
            else if (ph < 0.86f) o = 0.38f;
            else if (ph < 0.92f) o = 0.38f + 0.45f * Smooth((ph - 0.86f) / 0.06f);
            else o = 0.83f * (1 - Smooth((ph - 0.92f) / 0.07f));

            float za = 10.2f - ann, zt = 10.0f - ann;
            mo.SetAxis(2.05f, 0, 9.7f - ann, 2.05f, 0, 10.9f - ann);
            to.SetAxis(-2.25f, 0, 9.85f - ann, -2.25f, 0, 10.8f - ann);
            amvl.SetAxis(1.0f, 0, za, 2.2f + (1.3f - 2.2f) * o, 0, za - 0.45f - 1.4f * o);
            pmvl.SetAxis(3.1f, 0, za, 2.25f + (2.9f - 2.25f) * o, 0, za - 0.45f - 0.7f * o);
            tv1.SetAxis(-3.2f, 0, zt, -2.3f + (-3.0f + 2.3f) * o, 0, zt - 0.4f - 0.9f * o);
            tv2.SetAxis(-1.3f, 0, zt, -2.25f + (-1.5f + 2.25f) * o, 0, zt - 0.4f - 1.2f * o);
            bool systole = ph < 0.40f;
            mi.Enabled = !systole; ti.Enabled = !systole; ot.Enabled = systole;
        });
    }
}
