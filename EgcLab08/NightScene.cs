// Varianta A: scena de noapte (piațetă cu felinare, lună și lanternă).
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Egc;

/// <summary>
/// TEMA, varianta A. O piațetă noaptea, luminată de trei feluri de lumină (calculate în night.frag, Blinn-Phong pe fragment):
///   - luna: lumină direcțională, slabă și albăstruie (uMoonDir, uMoonColor, uMoonStrength);
///   - 4 felinare: lumini punctiforme cu atenuare, ale căror poziții și intensități sunt TABLOURI de uniforme
///     (uLampPos[i], uLampPower[i]); se aprind și se sting lin, pe rând, cu Space (Tween pe intensitate);
///   - lanterna: lumină spot legată de cameră (din Camera.Position spre Camera.Target), cu con cu margine netedă;
///     C o aprinde / o stinge lin (Tween pe uSpotPower).
/// Obiecte scalate neuniform: pereții, acoperișurile, bancile, crestele copacilor (matricea normalelor, TODO 8.2).
/// Acoperișul este o formă construită aici (GableRoof), cu normale proprii pentru fiecare față (tasta V le arată).
/// Bonus: felinarele pâlpâie (fiecare în alt ritm), iar ferestrele caselor sunt luminate (desenate fără iluminare).
/// Toate animațiile folosesc timpul de JOC (dt), deci pauza și scara timpului merg și aici.
/// </summary>
public sealed class NightScene : Scene
{
    private const string ToggleLamps = "felinarele: aprinde / stinge pe rând";
    private const string ToggleFlashlight = "lanterna: pornită / oprită";
    private const string ToggleFlicker = "felinarele: pâlpâire pornită / oprită";

    private const int LampCount = 4;            // trebuie să fie egal cu LAMPS din night.frag
    private const float LampOn = 2.0f;          // intensitatea unui felinar aprins
    private const float FlashlightOn = 0.7f;    // intensitatea lanternei pornite
    private const float FadeSeconds = 0.8f;     // cât durează aprinderea / stingerea unui felinar
    private const float StaggerSeconds = 0.4f;  // pauza dintre două felinare consecutive

    private static readonly Vector3 LampColor = new(1.0f, 0.75f, 0.4f);   // lumină caldă

    // Formele (reutilizate de mai multe obiecte).
    private Mesh _cube = null!, _sphere = null!, _cylinder = null!, _roof = null!;

    // Materialul scenei: night.frag (toate obiectele luminate au aceleași uniforme).
    private Material _night = null!;

    // Felinarele.
    private readonly Tween[] _lampTweens = new Tween[LampCount];
    private readonly Vector3[] _lampPositions = new Vector3[LampCount];
    private readonly SceneObject[] _bulbs = new SceneObject[LampCount];
    private readonly float[] _lampPower = new float[LampCount];   // intensitatea efectivă (cu pâlpâire), pentru Describe
    private bool _lampsOn = true;
    private int _nextLamp = LampCount;   // LampCount = nu se mai aprinde / stinge niciun felinar
    private float _switchTimer;

    // Lanterna.
    private Tween _flashlight = null!;
    private bool _flashlightOn = true;

    // Pâlpâirea.
    private bool _flicker = true;
    private float _time;

    public override string Name => "noapte";

    public override IEnumerable<string> ActionNames => new[] { ToggleLamps, ToggleFlashlight, ToggleFlicker };

    public override string Status
    {
        get
        {
            int lit = _lampTweens.Count(t => t.Scalar > 0.05f);
            return $"felinare {lit}/{LampCount} | lanternă {(_flashlightOn ? "pornită" : "oprită")} | pâlpâire {(_flicker ? "da" : "nu")}";
        }
    }

    protected override void Load(Input input)
    {
        CameraPosition = new Vector3(0.0f, 4.5f, 13.0f);
        CameraTarget = new Vector3(0.0f, 1.6f, 0.0f);

        input.Bind(ToggleLamps, Keys.Space);
        input.Bind(ToggleFlashlight, Keys.C);
        input.Bind(ToggleFlicker, Keys.Y);

        // --- Materialul: parametrii reglabili cu săgețile + uniformele constante ------------------
        _night = AddMaterial("noapte", "phong.vert", "night.frag")
            .Param("uMoonStrength", 0.0f, 1.5f, 0.35f)
            .Param("uKs", 0.0f, 1.5f, 0.4f)
            .Param("uShininess", 1.0f, 128.0f, 24.0f)
            .Param("uSpotAngle", 5.0f, 60.0f, 25.0f);

        _night.Uniforms.Set("uAmbient", new Vector3(0.035f, 0.045f, 0.08f));
        _night.Uniforms.Set("uMoonDir", Vector3.Normalize(new Vector3(-0.4f, -0.8f, -0.45f)));   // direcția în care MERGE lumina
        _night.Uniforms.Set("uMoonColor", new Vector3(0.45f, 0.55f, 1.0f));
        _night.Uniforms.Set("uLampColor", LampColor);

        // --- Formele ---------------------------------------------------------------------------
        _cube = AddMesh(Shapes.Cube());
        _sphere = AddMesh(Shapes.Sphere(1.0f, 24, 12));
        _cylinder = AddMesh(Shapes.Cylinder(1.0f, 1.0f, 24));   // rază 1, înălțime 1: se scalează pe obiect
        _roof = AddMesh(GableRoof());
        Mesh bulbMesh = AddMesh(Shapes.Sphere(0.16f, 16, 8));
        Mesh floor = AddMesh(Shapes.Quad(30.0f, 30.0f));
        Mesh torus = AddMesh(Shapes.Torus(1.4f, 0.1f, 32, 12));

        // --- Podeaua ---------------------------------------------------------------------------
        SceneObject ground = AddObject("podea", floor, _night);
        ground.Transform.Rotation = new Vector3(-90, 0, 0);
        ground.Tint = new Color4(0.28f, 0.29f, 0.32f, 1.0f);
        ground.ShowNormals = false;

        // --- Casele (scalare neuniformă!) ---------------------------------------------------------
        House("casa 1", new Vector3(-6.5f, 0, -6.0f), 0, new Vector3(3.2f, 2.4f, 2.6f), new Color4(0.78f, 0.68f, 0.55f, 1));
        House("casa 2", new Vector3(0.0f, 0, -8.0f), 0, new Vector3(4.0f, 3.0f, 2.8f), new Color4(0.7f, 0.74f, 0.8f, 1));
        House("casa 3", new Vector3(6.5f, 0, -6.0f), 0, new Vector3(3.0f, 2.2f, 2.6f), new Color4(0.8f, 0.62f, 0.55f, 1));
        House("casa 4", new Vector3(-10.0f, 0, 1.0f), 90, new Vector3(3.0f, 2.6f, 2.6f), new Color4(0.72f, 0.76f, 0.62f, 1));
        House("casa 5", new Vector3(10.0f, 0, 1.0f), -90, new Vector3(3.0f, 2.4f, 2.6f), new Color4(0.76f, 0.7f, 0.7f, 1));

        // --- Fântâna din centru -------------------------------------------------------------------
        var stone = new Color4(0.6f, 0.6f, 0.62f, 1.0f);
        Solid("fântână: bazin", _cylinder, new Vector3(0, 0.2f, 0), new Vector3(1.4f, 0.4f, 1.4f), stone);
        Solid("fântână: margine", torus, new Vector3(0, 0.4f, 0), Vector3.One, stone);
        Solid("fântână: coloană", _cylinder, new Vector3(0, 1.05f, 0), new Vector3(0.18f, 1.3f, 0.18f), stone);
        Solid("fântână: vârf", _sphere, new Vector3(0, 1.8f, 0), new Vector3(0.3f, 0.22f, 0.3f), stone);

        // --- Băncile și copacii --------------------------------------------------------------------
        Bench("bancă stânga", new Vector3(-2.6f, 0, 2.4f));
        Bench("bancă dreapta", new Vector3(2.6f, 0, 2.4f));
        Tree("copac stânga", new Vector3(-7.0f, 0, 4.5f));
        Tree("copac dreapta", new Vector3(7.0f, 0, 4.5f));

        // --- Felinarele: stâlp + bec (sferă desenată fără iluminare) + intensitate animată --------------
        Vector2[] lampXZ = { new(-4.5f, -3.0f), new(4.5f, -3.0f), new(-4.5f, 3.5f), new(4.5f, 3.5f) };
        var iron = new Color4(0.12f, 0.12f, 0.14f, 1.0f);
        for (int i = 0; i < LampCount; i++)
        {
            float x = lampXZ[i].X, z = lampXZ[i].Y;
            Solid($"stâlp {i + 1}", _cylinder, new Vector3(x, 1.5f, z), new Vector3(0.07f, 3.0f, 0.07f), iron);
            Solid($"soclu {i + 1}", _cylinder, new Vector3(x, 0.125f, z), new Vector3(0.15f, 0.25f, 0.15f), iron);

            _lampPositions[i] = new Vector3(x, 3.15f, z);
            _night.Uniforms.Set($"uLampPos[{i}]", _lampPositions[i]);

            SceneObject bulb = AddObject($"bec {i + 1}", bulbMesh);   // fără material: shaderul de bază, fără lumină
            bulb.Transform.Position = _lampPositions[i];
            bulb.ShowNormals = false;
            _bulbs[i] = bulb;

            _lampTweens[i] = Tween.Float(LampOn, LampOn, FadeSeconds, Easing.EaseInOut);
        }

        _flashlight = Tween.Float(FlashlightOn, FlashlightOn, 0.6f, Easing.EaseInOut);

        UpdateUniforms();
    }

    // =====================================================================================
    // Construirea obiectelor
    // =====================================================================================

    /// <summary>Un obiect luminat (materialul scenei), cu transformarea și culoarea date.</summary>
    private SceneObject Solid(string name, Mesh mesh, Vector3 position, Vector3 scale, Color4 tint,
                              SceneObject? parent = null, Vector3 rotation = default)
    {
        SceneObject obj = AddObject(name, mesh, _night);
        obj.Transform.Position = position;
        obj.Transform.Scale = scale;
        obj.Transform.Rotation = rotation;
        obj.Tint = tint;
        obj.Parent = parent;
        return obj;
    }

    /// <summary>Un obiect care "luminează singur": desenat fără iluminare, cu shaderul de bază (culoare × Tint).</summary>
    private SceneObject Glow(string name, Mesh mesh, Vector3 position, Vector3 scale, Color4 tint, SceneObject? parent)
    {
        SceneObject obj = AddObject(name, mesh);
        obj.Transform.Position = position;
        obj.Transform.Scale = scale;
        obj.Tint = tint;
        obj.Parent = parent;
        obj.ShowNormals = false;
        return obj;
    }

    /// <summary>
    /// O casă: corp (cub scalat neuniform), acoperiș în două ape, ușă și două ferestre luminate.
    /// Piesele sunt copiii unui obiect "rădăcină" fără scalare, care o poziționează și o rotește.
    /// În sistemul casei, fața este spre +Z.
    /// </summary>
    private void House(string name, Vector3 position, float rotationY, Vector3 size, Color4 wall)
    {
        SceneObject root = AddObject(name, (Mesh?)null);
        root.Transform.Position = position;
        root.Transform.Rotation = new Vector3(0, rotationY, 0);

        Solid($"{name}: pereți", _cube, new Vector3(0, size.Y / 2.0f, 0), size, wall, root);

        const float roofHeight = 1.0f;
        Solid($"{name}: acoperiș", _roof, new Vector3(0, size.Y, 0),
              new Vector3(size.X + 0.5f, roofHeight, size.Z + 0.4f), new Color4(0.45f, 0.18f, 0.15f, 1.0f), root);

        Solid($"{name}: ușă", _cube, new Vector3(0, 0.55f, size.Z / 2.0f + 0.02f),
              new Vector3(0.6f, 1.1f, 0.06f), new Color4(0.25f, 0.15f, 0.08f, 1.0f), root);

        var windowColor = new Color4(1.0f, 0.85f, 0.45f, 1.0f);
        foreach (float side in new[] { -1.0f, 1.0f })
        {
            Glow($"{name}: fereastră", _cube, new Vector3(side * size.X * 0.28f, size.Y * 0.6f, size.Z / 2.0f + 0.03f),
                 new Vector3(0.55f, 0.6f, 0.05f), windowColor, root);
        }
    }

    private void Bench(string name, Vector3 position)
    {
        SceneObject root = AddObject(name, (Mesh?)null);
        root.Transform.Position = position;

        var wood = new Color4(0.45f, 0.3f, 0.18f, 1.0f);
        Solid($"{name}: scaun", _cube, new Vector3(0, 0.5f, 0), new Vector3(1.6f, 0.1f, 0.5f), wood, root);
        Solid($"{name}: spătar", _cube, new Vector3(0, 0.8f, -0.22f), new Vector3(1.6f, 0.5f, 0.08f), wood, root);
        Solid($"{name}: picior", _cube, new Vector3(-0.7f, 0.25f, 0), new Vector3(0.1f, 0.5f, 0.4f), wood, root);
        Solid($"{name}: picior", _cube, new Vector3(0.7f, 0.25f, 0), new Vector3(0.1f, 0.5f, 0.4f), wood, root);
    }

    private void Tree(string name, Vector3 position)
    {
        SceneObject root = AddObject(name, (Mesh?)null);
        root.Transform.Position = position;

        Solid($"{name}: trunchi", _cylinder, new Vector3(0, 0.7f, 0), new Vector3(0.15f, 1.4f, 0.15f),
              new Color4(0.3f, 0.2f, 0.12f, 1.0f), root);
        Solid($"{name}: coroană", _sphere, new Vector3(0, 2.3f, 0), new Vector3(1.0f, 1.25f, 1.0f),
              new Color4(0.12f, 0.3f, 0.13f, 1.0f), root);
    }

    /// <summary>
    /// Acoperișul în două ape: o prismă triunghiulară cu baza 1 × 1 în planul XZ (centrată), cu creasta
    /// pe axa Z, la înălțimea 1. Se scalează pe obiect (lățime, înălțime, adâncime).
    /// Fiecare față are VÂRFURILE EI, cu normala ei (muchii dure, secțiunea 2.4); baza (ascunsă) lipsește.
    /// Normalele sunt perpendiculare pe forma de bază; matricea normalelor le corectează la scalare.
    /// Sensul de parcurgere: trigonometric, privind fiecare față din afară.
    /// </summary>
    private static Mesh GableRoof()
    {
        var vertices = new List<float>();
        var indices = new List<uint>();

        void Vertex(Vector3 p, Vector3 n, float u, float v)
        {
            vertices.AddRange(new[] { p.X, p.Y, p.Z, 1.0f, 1.0f, 1.0f, u, v, n.X, n.Y, n.Z });
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            uint first = (uint)(vertices.Count / Mesh.FloatsPerVertex);
            Vertex(a, n, 0, 0);
            Vertex(b, n, 1, 0);
            Vertex(c, n, 0.5f, 1);
            indices.AddRange(new[] { first, first + 1, first + 2 });
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            uint first = (uint)(vertices.Count / Mesh.FloatsPerVertex);
            Vertex(a, n, 0, 0);
            Vertex(b, n, 1, 0);
            Vertex(c, n, 1, 1);
            Vertex(d, n, 0, 1);
            indices.AddRange(new[] { first, first + 1, first + 2, first + 2, first + 3, first });
        }

        // Frontonul din față (+Z) și cel din spate (-Z).
        Triangle(new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0, 1, 0.5f), new Vector3(0, 0, 1));
        Triangle(new Vector3(0.5f, 0, -0.5f), new Vector3(-0.5f, 0, -0.5f), new Vector3(0, 1, -0.5f), new Vector3(0, 0, -1));

        // Cele două pante. Normala pantei drepte: perpendiculară pe muchia (0.5, -1, 0), spre exterior = (1, 0.5, 0).
        Vector3 right = Vector3.Normalize(new Vector3(1.0f, 0.5f, 0.0f));
        Vector3 left = Vector3.Normalize(new Vector3(-1.0f, 0.5f, 0.0f));
        Quad(new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0, 1, -0.5f), new Vector3(0, 1, 0.5f), right);
        Quad(new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0, 1, 0.5f), new Vector3(0, 1, -0.5f), left);

        return new Mesh(vertices.ToArray(), indices.ToArray());
    }

    // =====================================================================================
    // Animația și uniformele
    // =====================================================================================

    public override void Update(float dt, Input input)
    {
        base.Update(dt, input);   // rotește obiectele cu Spin (aici niciunul) și mișcă lumina implicită a scenei de bază
        _time += dt;

        // --- Tastele -----------------------------------------------------------------------------
        if (input.WasPressed(ToggleLamps))
        {
            _lampsOn = !_lampsOn;
            _nextLamp = 0;
            _switchTimer = 0.0f;
            ConsolePanel.PrintMessage($"felinarele: se {(_lampsOn ? "aprind" : "sting")} pe rând");
        }
        if (input.WasPressed(ToggleFlashlight))
        {
            _flashlightOn = !_flashlightOn;
            _flashlight.GoTo(_flashlightOn ? FlashlightOn : 0.0f, 0.6f);
            ConsolePanel.PrintMessage($"lanterna: {(_flashlightOn ? "pornită" : "oprită")}");
        }
        if (input.WasPressed(ToggleFlicker))
        {
            _flicker = !_flicker;
            ConsolePanel.PrintMessage($"pâlpâirea felinarelor: {(_flicker ? "pornită" : "oprită")}");
        }

        // --- Aprinderea / stingerea pe rând: la fiecare StaggerSeconds pornește tranziția următorului felinar ------
        if (_nextLamp < LampCount)
        {
            _switchTimer -= dt;
            while (_nextLamp < LampCount && _switchTimer <= 0.0f)
            {
                _lampTweens[_nextLamp].GoTo(_lampsOn ? LampOn : 0.0f, FadeSeconds);
                _nextLamp++;
                _switchTimer += StaggerSeconds;
            }
        }

        foreach (Tween tween in _lampTweens) tween.Update(dt);
        _flashlight.Update(dt);

        UpdateUniforms();
    }

    /// <summary>Trimite materialului intensitățile felinarelor (cu pâlpâire) și lanterna; becurile urmează intensitatea.</summary>
    private void UpdateUniforms()
    {
        for (int i = 0; i < LampCount; i++)
        {
            // Pâlpâirea: două sinusoide mici, cu ritm diferit pentru fiecare felinar.
            float flick = 1.0f;
            if (_flicker)
            {
                flick = 1.0f + 0.05f * MathF.Sin(_time * (7.0f + 2.3f * i) + 1.7f * i)
                             + 0.03f * MathF.Sin(_time * (17.0f + 3.1f * i) + 0.9f * i);
            }

            float power = MathF.Max(_lampTweens[i].Scalar, 0.0f) * flick;
            _lampPower[i] = power;
            _night.Uniforms.Set($"uLampPower[{i}]", power);

            // Becul: luminozitatea urmează intensitatea felinarului.
            float glow = Math.Clamp(power / LampOn, 0.0f, 1.2f);
            Vector3 c = LampColor * (0.1f + 0.9f * glow);
            _bulbs[i].Tint = new Color4(c.X, c.Y, c.Z, 1.0f);
        }

        // Lanterna: din cameră spre țintă.
        Vector3 cameraPosition = Camera.Position;
        _night.Uniforms.Set("uSpotPos", cameraPosition);
        _night.Uniforms.Set("uSpotDir", Vector3.Normalize(Camera.Target - cameraPosition));
        _night.Uniforms.Set("uSpotPower", MathF.Max(_flashlight.Scalar, 0.0f));
    }

    public override IEnumerable<string> Describe()
    {
        yield return $"Obiecte        : {Objects.Count}   materiale: {Materials.Count}";
        Vector3 moon = _night.Uniforms.Get<Vector3>("uMoonDir");
        yield return $"Luna           : direcția ({moon.X:0.00}, {moon.Y:0.00}, {moon.Z:0.00}), intensitatea {_night.Uniforms.Get<float>("uMoonStrength"):0.##}";
        for (int i = 0; i < LampCount; i++)
        {
            Vector3 p = _lampPositions[i];
            yield return $"Felinar {i + 1}      : poziția ({p.X:0.0}, {p.Y:0.0}, {p.Z:0.0}), intensitatea {_lampPower[i]:0.00}";
        }
        yield return $"Lanterna       : intensitatea {_flashlight.Scalar:0.00}, jumătate de con {_night.Uniforms.Get<float>("uSpotAngle"):0.#}°";
    }
}
