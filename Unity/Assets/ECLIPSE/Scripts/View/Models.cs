using Eclipse.Core;
using UnityEngine;

namespace Eclipse.Client
{
    /// <summary>Named attachment points on a model, used by effects and cameras.</summary>
    public sealed class ModelRig
    {
        public GameObject Root;
        public Transform Turret;        // rotates toward the aim (own unit) – may be null
        public Transform Radar;         // spins
        public Transform Propeller;     // spins with speed
        public Vector3 Stern, Bow, Funnel, Bridge, MastTop, Engine, Cockpit, SailTop;
        public Renderer[] Renderers;
    }

    /// <summary>Procedural placeholder models. Original designs, built from primitives at runtime.</summary>
    public static class Models
    {
        private static Mesh _glowQuad;

        /// <summary>Unit quad with UVs and orange vertex colour for additive glows.</summary>
        private static Mesh GlowQuad
        {
            get
            {
                if (_glowQuad != null) return _glowQuad;
                var c = new Color(1f, 0.6f, 0.3f, 0.9f);
                _glowQuad = new Mesh { name = "GlowQuad" };
                _glowQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
                _glowQuad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                _glowQuad.colors = new[] { c, c, c, c };
                _glowQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _glowQuad.RecalculateBounds();
                return _glowQuad;
            }
        }

        private struct Palette
        {
            public Color Hull, Deck, Super, Dark, Accent, Antifoul, Window, Light;
        }

        private static Palette PaletteFor(Team team)
        {
            bool blue = team == Team.Blue;
            return new Palette
            {
                Hull = blue ? new Color(0.44f, 0.49f, 0.55f) : new Color(0.50f, 0.48f, 0.44f),
                Deck = blue ? new Color(0.30f, 0.32f, 0.35f) : new Color(0.33f, 0.31f, 0.28f),
                Super = blue ? new Color(0.56f, 0.60f, 0.65f) : new Color(0.61f, 0.58f, 0.53f),
                Dark = new Color(0.12f, 0.13f, 0.14f),
                Accent = Materials.TeamColor(team),
                Antifoul = new Color(0.42f, 0.12f, 0.10f),
                Window = new Color(0.05f, 0.08f, 0.10f),
                Light = new Color(0.85f, 0.86f, 0.86f),
            };
        }

        public static ModelRig Build(UnitKind kind, Team team)
        {
            switch (kind)
            {
                case UnitKind.Destroyer: return BuildShip(Specs.Destroyer, team, true);
                case UnitKind.Frigate: return BuildShip(Specs.Frigate, team, false);
                case UnitKind.Submarine: return BuildSubmarine(Specs.Submarine, team);
                default: return BuildFighter(Specs.Fighter, team);
            }
        }

        private static GameObject MeshObject(string name, Mesh mesh, Transform parent)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Materials.Lit;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // ------------------------------------------------------------------ hull

        /// <summary>Lofted hull: fine entry, flared bow, wide transom, red antifouling below the waterline.</summary>
        private static void Hull(MeshBuilder mb, float L, float B, float D, float fb, Palette p)
        {
            const int N = 28;
            var stb = new Vector3[N + 1, 4];
            var prt = new Vector3[N + 1, 4];
            for (int i = 0; i <= N; i++)
            {
                float t = i / (float)N * 2f - 1f; // -1 stern .. +1 bow
                float z = t * L * 0.5f;
                float w = t >= 0
                    ? B * 0.5f * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(t, 2.2f)), 0.62f)
                    : B * 0.5f * (1f - 0.2f * Mathf.Pow(-t, 4f));
                float f = fb * (1f + 0.45f * Mathf.Pow(Mathf.Max(0f, t), 2f));
                float k = -D;
                if (t > 0.72f) k *= 1f - (t - 0.72f) / 0.28f * 0.75f;
                if (t < -0.82f) k *= 0.55f + 0.45f * (1f - (-t - 0.82f) / 0.18f);
                float flare = t > 0.3f ? 1f + 0.12f * (t - 0.3f) : 1f;
                stb[i, 0] = new Vector3(w * flare, f, z);
                stb[i, 1] = new Vector3(w * 0.97f, 0f, z);
                stb[i, 2] = new Vector3(w * 0.72f, k * 0.72f, z);
                stb[i, 3] = new Vector3(0f, k, z);
                for (int j = 0; j < 4; j++) prt[i, j] = new Vector3(-stb[i, j].x, stb[i, j].y, z);
            }
            for (int i = 0; i < N; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    Color c = j == 0 ? p.Hull : p.Antifoul;
                    mb.Quad(stb[i, j], stb[i + 1, j], stb[i + 1, j + 1], stb[i, j + 1], c);
                    mb.Quad(prt[i, j], prt[i, j + 1], prt[i + 1, j + 1], prt[i + 1, j], c);
                }
                mb.Quad(prt[i, 0], prt[i + 1, 0], stb[i + 1, 0], stb[i, 0], p.Deck);
            }
            for (int j = 0; j < 3; j++)
                mb.Quad(prt[0, j], stb[0, j], stb[0, j + 1], prt[0, j + 1], j == 0 ? p.Hull : p.Antifoul);
            // Boot-topping: thin dark band at the waterline.
            mb.Box(new Vector3(0, 0.25f, -L * 0.05f), new Vector3(B * 0.99f, 0.5f, L * 0.82f), p.Dark);
        }

        // ------------------------------------------------------------------ surface ships

        private static ModelRig BuildShip(UnitSpec s, Team team, bool destroyer)
        {
            var p = PaletteFor(team);
            float L = s.Length, B = s.Beam, D = s.Draft;
            float fb = destroyer ? 7f : 6f;
            var mb = new MeshBuilder();
            Hull(mb, L, B, D, fb, p);
            float deck = fb;

            // Forecastle details: anchor chain plates, VLS block.
            mb.Box(new Vector3(0, deck + 0.3f, L * 0.22f), new Vector3(B * 0.42f, 0.6f, L * 0.08f), p.Dark);
            for (int i = 0; i < 4; i++)
                mb.Box(new Vector3((i - 1.5f) * B * 0.1f, deck + 0.65f, L * 0.22f), new Vector3(B * 0.07f, 0.1f, L * 0.07f), MeshBuilder.Shade(p.Deck, 0.7f));
            // Breakwater.
            mb.Frustum(new Vector3(0, deck, L * 0.27f), new Vector2(B * 0.7f, 0.8f), new Vector2(B * 0.66f, 0.5f), 1.4f, p.Super);

            // Bridge superstructure (two tiers) with sloped faces.
            float bz = L * 0.1f;
            mb.Frustum(new Vector3(0, deck, bz), new Vector2(B * 0.8f, L * 0.16f), new Vector2(B * 0.72f, L * 0.14f), 6f, p.Super);
            mb.Frustum(new Vector3(0, deck + 6f, bz + L * 0.01f), new Vector2(B * 0.66f, L * 0.1f), new Vector2(B * 0.55f, L * 0.085f), 4f, p.Super, -0.5f);
            // Bridge windows and wings.
            mb.Box(new Vector3(0, deck + 8.4f, bz + L * 0.055f), new Vector3(B * 0.6f, 1.1f, 0.4f), p.Window);
            mb.Box(new Vector3(0, deck + 8.0f, bz + L * 0.03f), new Vector3(B * 0.95f, 0.5f, 3f), p.Super);
            // Flat sensor panels on the bridge faces (generic radar arrays).
            if (destroyer)
            {
                mb.Box(new Vector3(B * 0.33f, deck + 5.5f, bz + L * 0.03f), new Vector3(0.3f, 4f, 4f), Quaternion.Euler(0, 30, 0), p.Dark);
                mb.Box(new Vector3(-B * 0.33f, deck + 5.5f, bz + L * 0.03f), new Vector3(0.3f, 4f, 4f), Quaternion.Euler(0, -30, 0), p.Dark);
            }
            // Mast.
            float mz = bz - L * 0.04f;
            float mastBase = deck + 10f;
            mb.Frustum(new Vector3(0, mastBase, mz), new Vector2(2.6f, 2.6f), new Vector2(0.8f, 0.8f), 12f, p.Super);
            mb.Box(new Vector3(0, mastBase + 8f, mz), new Vector3(B * 0.55f, 0.35f, 0.35f), p.Super); // yardarm
            mb.Cylinder(new Vector3(0, mastBase + 13.5f, mz), 0.12f, 3f, Quaternion.Euler(-90, 0, 0), p.Light, 6);
            mb.Box(new Vector3(0, mastBase + 15.2f, mz), new Vector3(0.5f, 0.5f, 0.5f), p.Accent); // masthead light housing

            // Funnel(s) with team stripe.
            int funnels = destroyer ? 2 : 1;
            for (int f = 0; f < funnels; f++)
            {
                float fz = -L * (0.05f + 0.1f * f);
                mb.Frustum(new Vector3(0, deck, fz), new Vector2(B * 0.34f, 8f), new Vector2(B * 0.28f, 6f), 9f, p.Super, -0.8f);
                mb.Box(new Vector3(0, deck + 9.1f, fz - 0.8f), new Vector3(B * 0.26f, 0.4f, 5.4f), p.Dark);
                mb.Box(new Vector3(0, deck + 7f, fz - 0.6f), new Vector3(B * 0.3f, 0.8f, 6.6f), p.Accent);
            }

            // Aft superstructure / hangar and flight deck.
            float hz = -L * 0.27f;
            mb.Frustum(new Vector3(0, deck, hz), new Vector2(B * 0.78f, L * 0.13f), new Vector2(B * 0.74f, L * 0.12f), 6.5f, p.Super);
            mb.Box(new Vector3(0, deck + 3f, hz - L * 0.065f), new Vector3(B * 0.5f, 5f, 0.3f), MeshBuilder.Shade(p.Super, 0.8f)); // hangar door
            mb.Box(new Vector3(0, deck + 0.05f, -L * 0.42f), new Vector3(B * 0.85f, 0.1f, L * 0.13f), MeshBuilder.Shade(p.Deck, 1.15f));
            mb.Box(new Vector3(0, deck + 0.12f, -L * 0.42f), new Vector3(0.5f, 0.05f, L * 0.1f), p.Light);
            mb.Box(new Vector3(0, deck + 0.12f, -L * 0.42f), new Vector3(B * 0.6f, 0.05f, 0.5f), p.Light);

            // Point defence mounts (dome on a pedestal) fore and aft.
            Vector3[] ciws = { new Vector3(0, deck + 10f, bz + L * 0.07f), new Vector3(0, deck + 6.5f, hz) };
            foreach (var c in ciws)
            {
                mb.Cylinder(c + new Vector3(0, 0.8f, 0), 1.3f, 1.6f, Quaternion.Euler(-90, 0, 0), p.Super, 10);
                mb.BodyOfRevolution(c + new Vector3(0, 2.6f, 0), Quaternion.Euler(-90, 0, 0), 2.6f, 10, t => 1.2f * Mathf.Sqrt(Mathf.Max(0, 1 - t * t)) + 0.2f, p.Light);
            }
            // Life rafts along the sides.
            for (int i = 0; i < 4; i++)
            {
                float rz = -L * 0.02f - i * 3.2f;
                mb.Cylinder(new Vector3(B * 0.42f, deck + 1f, rz), 0.6f, 1.6f, Quaternion.Euler(-90, 0, 0), p.Light, 8);
                mb.Cylinder(new Vector3(-B * 0.42f, deck + 1f, rz), 0.6f, 1.6f, Quaternion.Euler(-90, 0, 0), p.Light, 8);
            }

            var root = new GameObject(destroyer ? "Destroyer" : "Frigate");
            MeshObject("Hull", mb.Build("ShipHull"), root.transform);

            // Main gun turret (separate so it can train).
            var tb = new MeshBuilder();
            float gunScale = destroyer ? 1f : 0.75f;
            tb.Frustum(Vector3.zero, new Vector2(5.2f, 7f) * gunScale, new Vector2(3.6f, 4.4f) * gunScale, 2.6f * gunScale, p.Super, 0.6f * gunScale);
            tb.Cylinder(new Vector3(0, 1.4f * gunScale, 6.2f * gunScale), 0.32f * gunScale, 8f * gunScale, Quaternion.identity, p.Super, 8);
            tb.Cylinder(new Vector3(0, 1.4f * gunScale, 3.0f * gunScale), 0.55f * gunScale, 1.6f * gunScale, Quaternion.identity, p.Dark, 8);
            var turret = MeshObject("Turret", tb.Build("Turret"), root.transform);
            turret.transform.localPosition = new Vector3(0, deck + 0.1f, L * 0.33f);

            // Rotating search radar.
            var rb = new MeshBuilder();
            rb.Box(new Vector3(0, 0.6f, 0), new Vector3(5.5f, 1.2f, 0.4f), p.Light);
            rb.Box(new Vector3(0, 0, 0), new Vector3(0.5f, 0.6f, 0.5f), p.Dark);
            var radar = MeshObject("Radar", rb.Build("Radar"), root.transform);
            radar.transform.localPosition = new Vector3(0, mastBase + 12.2f, mz);

            return new ModelRig
            {
                Root = root,
                Turret = turret.transform,
                Radar = radar.transform,
                Stern = new Vector3(0, 0.2f, -L * 0.5f),
                Bow = new Vector3(0, 0.5f, L * 0.47f),
                Funnel = new Vector3(0, deck + 9.5f, -L * 0.05f),
                Bridge = new Vector3(0, deck + 8.6f, bz + L * 0.05f),
                MastTop = new Vector3(0, mastBase + 15.5f, mz),
                Renderers = root.GetComponentsInChildren<Renderer>(),
            };
        }

        // ------------------------------------------------------------------ submarine

        private static ModelRig BuildSubmarine(UnitSpec s, Team team)
        {
            var p = PaletteFor(team);
            float L = s.Length, R = s.Beam * 0.5f;
            Color hull = new Color(0.07f, 0.08f, 0.09f);
            Color hull2 = new Color(0.10f, 0.11f, 0.12f);
            var mb = new MeshBuilder();
            mb.BodyOfRevolution(Vector3.zero, Quaternion.identity, L, 16, t =>
            {
                if (t > 0.86f) return R * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((t - 0.86f) / 0.14f, 2f)));
                if (t < 0.32f) return R * Mathf.Lerp(0.12f, 1f, Mathf.Pow(t / 0.32f, 0.75f));
                return R;
            }, hull, true, 22);

            // Sail with fairwater planes.
            float sz = L * 0.22f;
            mb.Frustum(new Vector3(0, R * 0.8f, sz), new Vector2(2.6f, 11f), new Vector2(2.2f, 8.5f), 7.2f, hull2, -0.6f);
            mb.Box(new Vector3(0, R + 4.2f, sz), new Vector3(9f, 0.35f, 2.2f), hull2);
            mb.Cylinder(new Vector3(0.4f, R + 8.2f, sz + 1.5f), 0.18f, 2.4f, Quaternion.Euler(-90, 0, 0), p.Dark, 6); // periscope
            mb.Cylinder(new Vector3(-0.4f, R + 8.0f, sz + 0.5f), 0.25f, 2f, Quaternion.Euler(-90, 0, 0), p.Dark, 6); // mast
            // Cruciform tail.
            float tz = -L * 0.43f;
            mb.Box(new Vector3(0, 0, tz), new Vector3(R * 3.2f, 0.3f, 4f), hull2);
            mb.Box(new Vector3(0, 0, tz), new Vector3(0.3f, R * 3.2f, 4f), hull2);
            // Team marking on the sail.
            mb.Box(new Vector3(1.15f, R + 5.6f, sz + 1f), new Vector3(0.05f, 0.7f, 2.4f), p.Accent);
            mb.Box(new Vector3(-1.15f, R + 5.6f, sz + 1f), new Vector3(0.05f, 0.7f, 2.4f), p.Accent);

            var root = new GameObject("Submarine");
            MeshObject("Hull", mb.Build("SubHull"), root.transform);

            var pb = new MeshBuilder();
            for (int i = 0; i < 7; i++)
                pb.Box(Vector3.zero, new Vector3(0.5f, R * 1.2f, 0.25f), Quaternion.Euler(0, 0, i * 360f / 7f) * Quaternion.Euler(0, 20, 0), new Color(0.25f, 0.2f, 0.12f));
            var prop = MeshObject("Propeller", pb.Build("Propeller"), root.transform);
            prop.transform.localPosition = new Vector3(0, 0, -L * 0.5f - 0.3f);

            return new ModelRig
            {
                Root = root,
                Propeller = prop.transform,
                Stern = new Vector3(0, 0, -L * 0.5f),
                Bow = new Vector3(0, 0, L * 0.5f),
                SailTop = new Vector3(0.4f, R + 9.5f, sz + 1.5f),
                Bridge = new Vector3(0, R + 7.5f, sz + 2f),
                Renderers = root.GetComponentsInChildren<Renderer>(),
            };
        }

        // ------------------------------------------------------------------ aircraft

        private static ModelRig BuildFighter(UnitSpec s, Team team)
        {
            bool blue = team == Team.Blue;
            Color body = blue ? new Color(0.50f, 0.56f, 0.63f) : new Color(0.56f, 0.54f, 0.48f);
            Color under = MeshBuilder.Shade(body, 1.15f);
            Color dark = new Color(0.15f, 0.16f, 0.17f);
            Color accent = Materials.TeamColor(team);
            var mb = new MeshBuilder();
            float L = s.Length;

            // Fuselage: pointed nose, constant mid-section, nozzle taper.
            mb.BodyOfRevolution(new Vector3(0, 0, 0), Quaternion.identity, L, 10, t =>
            {
                if (t > 0.72f) return 0.95f * Mathf.Pow(Mathf.Max(0f, (1f - t) / 0.28f), 0.8f) + 0.02f;
                if (t < 0.08f) return 0.8f;
                return 0.95f;
            }, body, true, 16, 0.85f);
            // Canopy.
            mb.BodyOfRevolution(new Vector3(0, 0.75f, L * 0.22f), Quaternion.identity, 4.2f, 8, t => 0.55f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(t * 2f - 1f, 2f))) + 0.02f,
                new Color(0.08f, 0.12f, 0.16f), true, 8, 0.9f);
            // Intakes.
            mb.Box(new Vector3(1.1f, -0.2f, L * 0.05f), new Vector3(0.9f, 1.2f, 5f), dark);
            mb.Box(new Vector3(-1.1f, -0.2f, L * 0.05f), new Vector3(0.9f, 1.2f, 5f), dark);
            // Delta wing (clockwise outline seen from above), mirrored.
            mb.Panel(new[] { new Vector3(0.6f, 0, L * 0.18f), new Vector3(6.5f, 0, -L * 0.22f), new Vector3(6.5f, 0, -L * 0.3f), new Vector3(0.6f, 0, -L * 0.33f) }, 0.35f, body);
            mb.Panel(new[] { new Vector3(-0.6f, 0, L * 0.18f), new Vector3(-0.6f, 0, -L * 0.33f), new Vector3(-6.5f, 0, -L * 0.3f), new Vector3(-6.5f, 0, -L * 0.22f) }, 0.35f, body);
            // Canards.
            mb.Panel(new[] { new Vector3(0.7f, 0.2f, L * 0.34f), new Vector3(2.6f, 0.2f, L * 0.27f), new Vector3(2.6f, 0.2f, L * 0.25f), new Vector3(0.7f, 0.2f, L * 0.24f) }, 0.15f, body);
            mb.Panel(new[] { new Vector3(-0.7f, 0.2f, L * 0.34f), new Vector3(-0.7f, 0.2f, L * 0.24f), new Vector3(-2.6f, 0.2f, L * 0.25f), new Vector3(-2.6f, 0.2f, L * 0.27f) }, 0.15f, body);
            // Twin canted fins with team-coloured tips.
            for (int side = -1; side <= 1; side += 2)
            {
                mb.Transform = Matrix4x4.TRS(new Vector3(side * 1.3f, 0.6f, 0), Quaternion.Euler(0, 0, -side * 14f), Vector3.one);
                mb.Fin(new[] { new Vector3(0, 0, -L * 0.18f), new Vector3(0, 3.6f, -L * 0.36f), new Vector3(0, 3.6f, -L * 0.43f), new Vector3(0, 0, -L * 0.44f) }, 0, 0.2f, body);
                mb.Box(new Vector3(0, 3.5f, -L * 0.4f), new Vector3(0.25f, 0.4f, 1.3f), accent);
                mb.Transform = Matrix4x4.identity;
            }
            // Twin nozzles.
            mb.Cylinder(new Vector3(0.55f, -0.1f, -L * 0.48f), 0.55f, 1.4f, Quaternion.identity, dark, 10);
            mb.Cylinder(new Vector3(-0.55f, -0.1f, -L * 0.48f), 0.55f, 1.4f, Quaternion.identity, dark, 10);
            // Underside lighter, roundels.
            mb.Box(new Vector3(0, -0.85f, 0), new Vector3(1.5f, 0.05f, L * 0.6f), under);
            mb.Box(new Vector3(4.5f, 0.2f, -L * 0.22f), new Vector3(1.1f, 0.05f, 1.1f), accent);
            mb.Box(new Vector3(-4.5f, 0.2f, -L * 0.22f), new Vector3(1.1f, 0.05f, 1.1f), accent);

            var root = new GameObject("Fighter");
            MeshObject("Airframe", mb.Build("Fighter"), root.transform);

            // Afterburner glow quads (additive) facing backward.
            for (int side = -1; side <= 1; side += 2)
            {
                var glow = new GameObject("EngineGlow");
                glow.transform.SetParent(root.transform, false);
                glow.transform.localPosition = new Vector3(side * 0.55f, -0.1f, -L * 0.5f - 0.3f);
                glow.transform.localRotation = Quaternion.Euler(0, 180, 0);
                glow.transform.localScale = Vector3.one * 1.6f;
                glow.AddComponent<MeshFilter>().sharedMesh = GlowQuad;
                var r = glow.AddComponent<MeshRenderer>();
                r.sharedMaterial = Materials.Glow;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return new ModelRig
            {
                Root = root,
                Engine = new Vector3(0, -0.1f, -L * 0.5f),
                Cockpit = new Vector3(0, 1.05f, L * 0.25f),
                Stern = new Vector3(0, 0, -L * 0.5f),
                Bow = new Vector3(0, 0, L * 0.5f),
                Renderers = root.GetComponentsInChildren<Renderer>(),
            };
        }
    }
}
