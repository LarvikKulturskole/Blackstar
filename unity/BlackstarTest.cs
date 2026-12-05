// Blackstar – Unity test (Unity 6 + VR template / URP)
// Put on an empty GameObject. Builds the pit level from primitives at runtime.
// Quest: left stick = walk, A/X = jump, stick up at the ladder = climb.
// Editor without headset: arrow keys / WASD + Space.
using UnityEngine;
using UnityEngine.XR;
using System.Collections.Generic;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class BlackstarTest : MonoBehaviour
{
    [Header("VR diorama")]
    public float worldScale = 0.16f;
    public Vector3 dioramaPos = new Vector3(0f, 0.8f, 1.6f);

    const float PIT0 = 14f, PIT1 = 22f, PITD = -3.7f, CONT0 = 14f, CONT1 = 18.4f, COAL = -0.6f;
    const float CEIL = 8f, WALLZ = 2.2f, RAILY = 3.9f, LIGHTX = 6f, LADX = 21.55f, Z = 0.6f;
    const float SPOT_I = 120f, SPOT_R = 15f, COAL_I = 18f, COAL_R = 14f;

    Transform world, lux, hips, torso, cone;
    Transform[] legU = new Transform[2], legL = new Transform[2], armU = new Transform[2], armL = new Transform[2];
    Transform[] eyes = new Transform[2];
    Light spot, coal;
    Material litBase, coneMat, coalMat;
    readonly List<Transform> crates = new List<Transform>();

    Vector2 pos; float vx, vy, phase, dead, deadFloor, camX, redT; bool ground = true, climbing, prevJump; int dir = 1;

    // ---------- materials / helpers ----------
    Material Lit(Color c) { var m = new Material(litBase); m.color = c; return m; }
    Material Unlit(Color c) { var m = new Material(Shader.Find("Sprites/Default")); m.color = c; return m; }

    GameObject Prim(PrimitiveType t, string n, Transform p, Vector3 lp, Vector3 ls, Material m)
    {
        var g = GameObject.CreatePrimitive(t); g.name = n;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(p, false); g.transform.localPosition = lp; g.transform.localScale = ls;
        g.GetComponent<Renderer>().sharedMaterial = m; return g;
    }
    GameObject Box(string n, Vector3 c, Vector3 s, Material m, Transform p = null) => Prim(PrimitiveType.Cube, n, p ? p : world, c, s, m);

    static Mesh ConeMesh(float r, float h, int seg)
    {   // apex at origin, opens toward -y
        var v = new Vector3[seg + 2]; var tr = new int[seg * 6];
        v[0] = Vector3.zero; v[seg + 1] = new Vector3(0, -h, 0);
        for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2 / seg; v[i + 1] = new Vector3(Mathf.Cos(a) * r, -h, Mathf.Sin(a) * r); }
        for (int i = 0; i < seg; i++) { int a = i + 1, b = (i + 1) % seg + 1; tr[i * 6] = 0; tr[i * 6 + 1] = a; tr[i * 6 + 2] = b; tr[i * 6 + 3] = seg + 1; tr[i * 6 + 4] = b; tr[i * 6 + 5] = a; }
        var m = new Mesh { vertices = v, triangles = tr }; m.RecalculateNormals(); m.RecalculateBounds(); return m;
    }
    GameObject ConeObj(string n, Transform p, float r, float h, Material m)
    {
        var g = new GameObject(n); g.transform.SetParent(p, false);
        g.AddComponent<MeshFilter>().sharedMesh = ConeMesh(r, h, 16);
        g.AddComponent<MeshRenderer>().sharedMaterial = m; return g;
    }
    Transform Pivot(string n, Transform p, Vector3 lp) { var t = new GameObject(n).transform; t.SetParent(p, false); t.localPosition = lp; return t; }

    // ---------- build ----------
    void Start()
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        litBase = tmp.GetComponent<Renderer>().sharedMaterial; Destroy(tmp);

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.22f, 0.23f, 0.27f);
        if (Camera.main) { Camera.main.clearFlags = CameraClearFlags.SolidColor; Camera.main.backgroundColor = new Color(0.05f, 0.045f, 0.04f); }
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.intensity = 0.35f;

        world = new GameObject("BlackstarWorld").transform;

        var stone = Lit(new Color(0.13f, 0.12f, 0.11f));
        var wallM = Lit(new Color(0.24f, 0.15f, 0.09f));
        var metal = Lit(new Color(0.16f, 0.16f, 0.17f));
        var crateM = Lit(new Color(0.30f, 0.20f, 0.11f));
        var black = Unlit(Color.black);

        // floor, pit, back wall, rail
        Box("FloorL", new Vector3((-12 + PIT0) / 2, -0.5f, Z), new Vector3(PIT0 + 12, 1, 3.2f), stone);
        Box("FloorR", new Vector3((PIT1 + 32) / 2, -0.5f, Z), new Vector3(32 - PIT1, 1, 3.2f), stone);
        Box("PitBottom", new Vector3((PIT0 + PIT1) / 2, PITD - 0.25f, Z), new Vector3(PIT1 - PIT0, 0.5f, 3.2f), stone);
        Box("BackWall", new Vector3(10, (PITD + CEIL) / 2, WALLZ + 0.1f), new Vector3(44, CEIL - PITD, 0.2f), wallM);
        Box("Rail", new Vector3(10, RAILY, Z), new Vector3(44, 0.08f, 0.08f), metal);

        // coal container (flush with floor), coal glow, light
        float cw = CONT1 - CONT0, cx = (CONT0 + CONT1) / 2, ch = -PITD;
        Box("ContFront", new Vector3(cx, PITD / 2, Z - 1.3f), new Vector3(cw, ch, 0.1f), metal);
        Box("ContBack", new Vector3(cx, PITD / 2, Z + 1.3f), new Vector3(cw, ch, 0.1f), metal);
        Box("ContL", new Vector3(CONT0 + 0.05f, PITD / 2, Z), new Vector3(0.1f, ch, 2.6f), metal);
        Box("ContR", new Vector3(CONT1 - 0.05f, PITD / 2, Z), new Vector3(0.1f, ch, 2.6f), metal);
        coalMat = Unlit(new Color(1f, 0.4f, 0.1f));
        Box("Coal", new Vector3(cx, COAL, Z), new Vector3(cw - 0.2f, 0.1f, 2.5f), coalMat);
        coal = new GameObject("CoalLight").AddComponent<Light>(); coal.type = LightType.Point;
        coal.color = new Color(1f, 0.48f, 0.16f); coal.transform.SetParent(world, false); coal.transform.localPosition = new Vector3(cx, COAL + 1f, Z);

        // ladder out of the pit
        Box("LadL", new Vector3(LADX - 0.25f, PITD / 2, WALLZ - 0.15f), new Vector3(0.06f, ch, 0.06f), metal);
        Box("LadR", new Vector3(LADX + 0.25f, PITD / 2, WALLZ - 0.15f), new Vector3(0.06f, ch, 0.06f), metal);
        for (float y = PITD + 0.3f; y < 0; y += 0.35f) Box("Rung", new Vector3(LADX, y, WALLZ - 0.15f), new Vector3(0.5f, 0.04f, 0.04f), metal);

        // searchlight + visible cone
        spot = new GameObject("Searchlight").AddComponent<Light>(); spot.type = LightType.Spot;
        spot.color = new Color(0.88f, 0.92f, 1f); spot.spotAngle = 20f; spot.innerSpotAngle = 10f; spot.shadows = LightShadows.Soft;
        spot.transform.SetParent(world, false); spot.transform.localPosition = new Vector3(LIGHTX, CEIL - 0.4f, Z);
        Box("Lamp", new Vector3(LIGHTX, CEIL - 0.25f, Z), new Vector3(0.5f, 0.3f, 0.5f), metal);
        coneMat = Unlit(new Color(0.8f, 0.86f, 1f, 0.10f));
        float h = CEIL - 0.4f; cone = ConeObj("Cone", world, Mathf.Tan(10f * Mathf.Deg2Rad) * h, h, coneMat).transform;
        cone.localPosition = spot.transform.localPosition;

        // crates on the rail
        for (int i = 0; i < 6; i++)
        {
            var c = Box("Crate", new Vector3(-8 + i * 7f + Random.Range(-1.5f, 1.5f), RAILY - 0.55f, Z), new Vector3(0.9f, 0.9f, 0.9f), crateM).transform;
            c.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; crates.Add(c);
        }

        BuildLux(black);
    }

    void BuildLux(Material black)
    {
        lux = new GameObject("Lux").transform; lux.SetParent(world, false);
        hips = Pivot("Hips", lux, new Vector3(0, 0.78f, Z));
        lux.localPosition = Vector3.zero;
        torso = Pivot("Torso", hips, Vector3.zero);
        Prim(PrimitiveType.Capsule, "Body", torso, new Vector3(0, 0.27f, 0), new Vector3(0.2f, 0.3f, 0.13f), black);
        var head = Pivot("Head", torso, new Vector3(0, 0.66f, 0));
        Prim(PrimitiveType.Sphere, "Skull", head, Vector3.zero, new Vector3(0.26f, 0.28f, 0.22f), black);
        for (int i = 0; i < 6; i++)
        {
            var s = ConeObj("Spike", head, 0.045f, 0.2f, black).transform;
            s.localRotation = Quaternion.Euler(0, 0, 180f + (i - 2.5f) * 28f + 10f); s.localPosition = s.localRotation * new Vector3(0, -0.11f, 0);
        }
        var eyeM = Unlit(new Color(1f, 0.95f, 0.7f));
        for (int i = 0; i < 2; i++) eyes[i] = Prim(PrimitiveType.Cube, "Eye", head, new Vector3(0.07f + i * 0.045f, 0.01f, -0.1f), new Vector3(0.05f, 0.012f, 0.01f), eyeM).transform;

        for (int i = 0; i < 2; i++)
        {
            float zo = i == 0 ? -0.04f : 0.04f;
            legU[i] = Pivot("LegU", hips, new Vector3(0, 0, zo));
            Prim(PrimitiveType.Cylinder, "Thigh", legU[i], new Vector3(0, -0.2f, 0), new Vector3(0.07f, 0.2f, 0.07f), black);
            legL[i] = Pivot("LegL", legU[i], new Vector3(0, -0.4f, 0));
            ConeObj("Shin", legL[i], 0.035f, 0.42f, black);

            armU[i] = Pivot("ArmU", torso, new Vector3(0, 0.47f, zo * 2.5f));
            Prim(PrimitiveType.Cylinder, "Upper", armU[i], new Vector3(0, -0.16f, 0), new Vector3(0.055f, 0.16f, 0.055f), black);
            armL[i] = Pivot("ArmL", armU[i], new Vector3(0, -0.32f, 0));
            ConeObj("Fore", armL[i], 0.028f, 0.34f, black);
        }
    }

    // ---------- input ----------
    Vector2 ReadStick(out bool jump)
    {
        Vector2 v = Vector2.zero; jump = false;
        var lh = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand); var rh = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (lh.isValid && lh.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 a)) v = a;
        if (rh.isValid && rh.TryGetFeatureValue(CommonUsages.primaryButton, out bool b) && b) jump = true;
        if (lh.isValid && lh.TryGetFeatureValue(CommonUsages.primaryButton, out bool c) && c) jump = true;
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k != null)
        {
            if (k.rightArrowKey.isPressed || k.dKey.isPressed) v.x = 1; if (k.leftArrowKey.isPressed || k.aKey.isPressed) v.x = -1;
            if (k.upArrowKey.isPressed || k.wKey.isPressed) v.y = 1; if (k.spaceKey.isPressed) jump = true;
        }
#else
        if (Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.1f) v.x = Input.GetAxisRaw("Horizontal");
        if (Input.GetAxisRaw("Vertical") > 0.5f) v.y = 1; if (Input.GetKey(KeyCode.Space)) jump = true;
#endif
        if (Mathf.Abs(v.x) < 0.12f) v.x = 0; return v;
    }

    // ---------- update ----------
    void Update()
    {
        if (!world) return;
        float dt = Mathf.Min(0.05f, Time.deltaTime), t = Time.time;
        var I = ReadStick(out bool jb); bool jumpReq = jb && !prevJump; prevJump = jb;

        // searchlight swing
        float a = 0.42f * Mathf.Sin(t * 0.55f), h = CEIL - 0.4f;
        float tx = LIGHTX + Mathf.Tan(a) * h;
        spot.transform.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg) * Quaternion.Euler(90, 0, 0);
        cone.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg);

        if (dead > 0) { dead += dt; vy -= 27 * dt; pos.y = Mathf.Max(deadFloor, pos.y + vy * dt); if (dead > 1.6f) Respawn(); }
        else if (climbing)
        {
            vx = 0; if (I.y > 0.3f) { pos.y += 2.4f * dt; phase += dt * 6; }
            if (pos.y >= 0) { pos.y = 0; pos.x = PIT1 + 0.35f; climbing = false; ground = true; }
        }
        else Move(I, jumpReq, dt, tx);

        foreach (var c in crates) { var p = c.localPosition; p.x -= 1.1f * dt; if (p.x < -12) p.x += crates.Count * 7f; c.localPosition = p; }
        float f = 0.85f + 0.15f * Mathf.Sin(t * 7.3f) * Mathf.Sin(t * 3.1f);
        coalMat.color = new Color(1f, 0.38f + 0.08f * f, 0.1f);
        redT -= dt; coneMat.color = redT > 0 ? new Color(1f, 0.25f, 0.2f, 0.16f) : new Color(0.8f, 0.86f, 1f, 0.10f);

        Pose(t); View(dt, f);
    }

    void Move(Vector2 I, bool jumpReq, float dt, float tx)
    {
        float target = I.x * (Mathf.Abs(I.x) > 0.65f ? 4.2f : 1.9f);
        vx += (target - vx) * Mathf.Min(1, dt * (ground ? 8 : 3)); if (Mathf.Abs(vx) > 0.05f) dir = vx > 0 ? 1 : -1;
        if (jumpReq && ground) { vy = 7.2f; ground = false; if (Mathf.Abs(I.x) > 0.3f) vx = Mathf.Sign(I.x) * Mathf.Max(Mathf.Abs(vx), 4.2f); }

        bool overPit = pos.x > PIT0 + 0.08f && pos.x < PIT1 - 0.08f;
        if (ground && pos.y == 0 && overPit) ground = false;
        if (ground && pos.y < 0 && pos.x > LADX - 0.4f && I.y > 0.5f) { climbing = true; pos.x = LADX; return; }
        if (!ground)
        {
            float py = pos.y; vy -= 20 * dt; pos.y += vy * dt;
            if (py >= 0 && pos.y <= 0 && !overPit) { pos.y = 0; vy = 0; ground = true; }
            else if (pos.y < 0)
            {
                bool inC = pos.x > CONT0 && pos.x < CONT1;
                if (inC && py >= COAL && pos.y <= COAL) { Die(COAL); return; }
                if (!inC && pos.y <= PITD) { pos.y = PITD; vy = 0; ground = true; }
            }
        }
        float nx = pos.x + vx * dt;
        if (pos.y < -0.05f) { nx = Mathf.Clamp(nx, PIT0 + 0.12f, PIT1 - 0.12f); if (pos.y < COAL && nx < CONT1 + 0.15f && pos.x >= CONT1 + 0.1f) nx = CONT1 + 0.15f; }
        pos.x = Mathf.Clamp(nx, -9, 29);
        phase += Mathf.Abs(vx) * dt * 3.2f;

        // spotted? (lit floor spot, unless a crate blocks the beam)
        if (ground && pos.y == 0 && Mathf.Abs(pos.x - tx) < 1.0f)
        {
            float lx = LIGHTX, ly = CEIL - 0.4f; bool blocked = false;
            foreach (var c in crates)
            {
                float cy = c.localPosition.y, k = (ly - cy) / ly, xi = lx + (pos.x - lx) * k;
                if (Mathf.Abs(xi - c.localPosition.x) < 0.45f) { blocked = true; break; }
            }
            if (!blocked) { Die(0); redT = 1.6f; }
        }
    }

    void Die(float floor) { dead = 0.001f; deadFloor = floor; vy = 0; }
    void Respawn() { pos = Vector2.zero; vx = vy = 0; ground = true; climbing = false; dir = 1; dead = 0; }

    void Pose(float t)
    {
        float sp = Mathf.Min(1, Mathf.Abs(vx) / 4), w = Mathf.Min(1, Mathf.Abs(vx) / 0.6f), p = phase;
        lux.localPosition = new Vector3(pos.x, pos.y, 0); lux.localScale = new Vector3(dir, 1, 1);
        float A = (0.5f + 0.4f * sp) * w, K = (0.8f + 0.9f * sp) * w;
        float l0u = A * Mathf.Sin(p), l0l = -K * Mathf.Max(0, Mathf.Cos(p)), l1u = A * Mathf.Sin(p + Mathf.PI), l1l = -K * Mathf.Max(0, Mathf.Cos(p + Mathf.PI));
        float a0u = -0.6f * w * Mathf.Sin(p) - 0.1f, a1u = 0.6f * w * Mathf.Sin(p) - 0.1f, al = 0.4f + 0.8f * sp;
        if (climbing) { float s = Mathf.Sin(phase); l0u = 0.9f + 0.4f * s; l1u = 0.9f - 0.4f * s; l0l = l1l = -1.4f; a0u = 2.6f - 0.3f * s; a1u = 2.6f + 0.3f * s; al = 0.6f; }
        else if (!ground && dead == 0) { l0u = 1.1f; l0l = -1.4f; l1u = 0.5f; l1l = -1.1f; a0u = 2.4f; a1u = 2.0f; }
        R(legU[0], l0u); R(legL[0], l0l); R(legU[1], l1u); R(legL[1], l1l);
        R(armU[0], a0u); R(armL[0], al); R(armU[1], a1u); R(armL[1], al);
        hips.localPosition = new Vector3(0, 0.78f - 0.04f * w * Mathf.Abs(Mathf.Sin(p)), Z);
        R(torso, -0.15f * sp);
        lux.localRotation = Quaternion.Euler(0, 0, dead > 0 ? dir * Mathf.Min(1.45f, dead * 3) * Mathf.Rad2Deg : 0);
        float bl = (t % 3.6f) < 0.12f ? 0.15f : 1f;
        foreach (var e in eyes) { var s = e.localScale; s.y = 0.012f * bl; e.localScale = s; }
        // climbing: seen from behind -> hide eyes
        foreach (var e in eyes) e.gameObject.SetActive(!climbing);
    }
    static void R(Transform tr, float rad) => tr.localRotation = Quaternion.Euler(0, 0, rad * Mathf.Rad2Deg);

    void View(float dt, float flick)
    {
        camX += (pos.x + dir * 1.2f - camX) * Mathf.Min(1, dt * 2.5f);
        float pitView = Mathf.Max(0, 1 - Mathf.Abs(pos.x - (PIT0 + PIT1) / 2) / 10);
        bool vr = XRSettings.isDeviceActive;
        float S = vr ? worldScale : 1f;
        if (vr) { world.localScale = Vector3.one * S; world.position = dioramaPos + new Vector3(-camX * S, -pitView * 0.25f, 0); }
        else
        {
            world.localScale = Vector3.one; world.position = Vector3.zero;
            var cam = Camera.main; if (cam) { cam.transform.position = new Vector3(camX, 2.2f - pitView * 0.6f, -9); cam.transform.LookAt(new Vector3(camX, 1.4f - pitView * 1.6f, 0)); }
        }
        // light range/intensity don't follow transform scale -> compensate
        spot.range = SPOT_R * S; spot.intensity = SPOT_I * S * S; spot.shadowNearPlane = 0.1f * S;
        coal.range = COAL_R * S; coal.intensity = COAL_I * flick * S * S;
    }
}
