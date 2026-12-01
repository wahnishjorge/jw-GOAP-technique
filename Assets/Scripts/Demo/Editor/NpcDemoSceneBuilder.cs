using GoapSystem.Demo;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GoapSystem.DemoEditor
{
    // Builds a small playground for the NPC profile: a ground plane with one labelled building per
    // GoapAgent.LocationSlot the profile uses (Home, Work Place, Food Shack, Rest Area), a baked
    // NavMesh, the Agent prefab wired to those locations, a status label over its head, a
    // top-down follow camera and a stats HUD. Re-running it rebuilds the scene from scratch.
    public static class NpcDemoSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/NPC_Demo.unity";
        const string MaterialsFolder = "Assets/Materials/Demo";
        const string AgentPrefabPath = "Assets/Prefabs/Agent.prefab";

        const float GroundSize = 40f;
        const float CornerOffset = 12f;
        const float BuildingSize = 4f;
        const float BuildingHeight = 3f;
        const float PointDistanceFromBuilding = 3.5f;

        struct LocationSpec
        {
            public GoapAgent.LocationSlot slot;
            public string title;
            public string subtitle;
            public Vector3 corner;
            public Color color;

            // Optional: place the building here instead of in its corner, at this size, with its
            // walk-to point on the side facing `facing`.
            public bool useCustomPlacement;
            public Vector3 buildingPosition;
            public Vector3 buildingSize;
            public Vector3 facing;
        }

        static readonly LocationSpec[] Locations =
        {
            new() { slot = GoapAgent.LocationSlot.Home, title = "Home", subtitle = "Sleep: + Stamina",
                corner = new Vector3(-1, 0, 1), color = new Color(0.30f, 0.52f, 0.88f) },
            new() { slot = GoapAgent.LocationSlot.WorkPlace, title = "Work Place", subtitle = "Work goal",
                corner = new Vector3(1, 0, 1), color = new Color(0.88f, 0.55f, 0.20f) },
            new() { slot = GoapAgent.LocationSlot.FoodShack, title = "Food Shack", subtitle = "+ Health",
                corner = new Vector3(1, 0, -1), color = new Color(0.30f, 0.70f, 0.40f) },
            // A small break hut right next to the Work Place: a quick stamina top-up so the NPC
            // can keep working instead of walking all the way Home (Sleep is still needed to
            // clear Sleepiness, which a break doesn't touch).
            new() { slot = GoapAgent.LocationSlot.RestingPosition, title = "Break Area", subtitle = "+ Stamina (quick)",
                color = new Color(0.60f, 0.42f, 0.82f),
                // Tucked beside the Work Place, away from the Home and Food Shack routes, so the
                // NPC only gets there on purpose.
                useCustomPlacement = true, buildingPosition = new Vector3(4.5f, 0, 16.5f),
                buildingSize = new Vector3(2.5f, 1.6f, 2.5f), facing = Vector3.back },
        };

        [MenuItem("GOAP/Build NPC Demo Scene")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Rebuild NPC demo scene?",
                    $"{ScenePath} already exists and will be rebuilt from scratch.", "Rebuild", "Cancel"))
            {
                return;
            }

            Build();
        }

        public static string Build()
        {
            if (TMP_Settings.defaultFontAsset == null)
            {
                return "TextMesh Pro essentials are missing: run Window > TextMeshPro > Import TMP Essential Resources first.";
            }

            var agentPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AgentPrefabPath);
            if (agentPrefab == null) return $"Agent prefab not found at {AgentPrefabPath}.";

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // ---- Systems: lets GoapAgent get its GoapFactory injected ----------------------------
            var systems = new GameObject("GOAP Systems");
            systems.AddComponent<DependencyInjection.Injector>();
            systems.AddComponent<GoapFactory>();

            // ---- Environment (everything under here is baked into the NavMesh) -------------------
            var environment = new GameObject("Environment");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(environment.transform);
            ground.transform.localScale = new Vector3(GroundSize / 10f, 1f, GroundSize / 10f);
            ground.GetComponent<Renderer>().sharedMaterial = GetMaterial("Ground", new Color(0.42f, 0.50f, 0.36f));

            var locationsRoot = new GameObject("Locations");
            var points = new Transform[Locations.Length];

            for (int i = 0; i < Locations.Length; i++)
            {
                points[i] = BuildLocation(Locations[i], environment.transform, locationsRoot.transform);
            }

            // ---- Agent ---------------------------------------------------------------------------
            var agentGo = (GameObject)PrefabUtility.InstantiatePrefab(agentPrefab, scene);
            agentGo.name = "NPC";
            agentGo.transform.position = Vector3.zero;
            var agent = agentGo.GetComponent<GoapAgent>();

            var so = new SerializedObject(agent);
            for (int i = 0; i < Locations.Length; i++)
            {
                so.FindProperty(FieldFor(Locations[i].slot)).objectReferenceValue = points[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            BuildStatusLabel(agentGo);

            // ---- Camera ----------------------------------------------------------------------------
            var cam = Camera.main;
            cam.name = "Main Camera";
            cam.fieldOfView = 45f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.18f, 0.22f);
            var follow = cam.gameObject.AddComponent<TopDownFollowCamera>();
            follow.Target = agentGo.transform;
            follow.SnapToTarget();

            // ---- HUD -------------------------------------------------------------------------------
            BuildHud(agent);

            // ---- Save, then bake the NavMesh into an asset next to the scene ---------------------
            EditorSceneManager.SaveScene(scene, ScenePath);
            BakeNavMesh(environment);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();

            Selection.activeGameObject = agentGo;
            return $"Built {ScenePath}";
        }

        static string FieldFor(GoapAgent.LocationSlot slot) => slot switch
        {
            GoapAgent.LocationSlot.RestingPosition => "restingPosition",
            GoapAgent.LocationSlot.FoodShack => "foodShack",
            GoapAgent.LocationSlot.WorkPlace => "workPlacePosition",
            _ => "homePosition",
        };

        // A coloured building in one corner, a disc on the ground in front of it marking the exact
        // point the NPC walks to (that's the Transform the agent's location slot points at), and a
        // camera-facing sign above the building.
        static Transform BuildLocation(LocationSpec spec, Transform environment, Transform locationsRoot)
        {
            Vector3 buildingPos = spec.useCustomPlacement ? spec.buildingPosition : spec.corner * CornerOffset;
            Vector3 size = spec.useCustomPlacement ? spec.buildingSize : new Vector3(BuildingSize, BuildingHeight, BuildingSize);
            Vector3 towardPoint = spec.useCustomPlacement ? spec.facing.normalized : (-spec.corner).normalized;
            // Keep the walk-to point the same 1.5m clear of the building's edge whatever its size.
            float pointDistance = PointDistanceFromBuilding - BuildingSize / 2f + size.x / 2f;

            var building = GameObject.CreatePrimitive(PrimitiveType.Cube);
            building.name = $"{spec.title} Building";
            building.transform.SetParent(environment);
            building.transform.position = buildingPos + Vector3.up * (size.y / 2f);
            building.transform.localScale = size;
            building.GetComponent<Renderer>().sharedMaterial = GetMaterial(spec.title, spec.color);

            var location = new GameObject(spec.title);
            location.transform.SetParent(locationsRoot);
            location.transform.position = buildingPos + towardPoint * pointDistance;

            var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "Marker";
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(location.transform, false);
            marker.transform.localPosition = Vector3.up * 0.02f;
            marker.transform.localScale = new Vector3(2.2f, 0.02f, 2.2f);
            marker.GetComponent<Renderer>().sharedMaterial = GetMaterial($"{spec.title} Marker", Color.Lerp(spec.color, Color.white, 0.35f));

            var sign = CreateWorldText($"{spec.title} Sign", building.transform.position + Vector3.up * (size.y / 2f + 1.4f),
                $"<b>{spec.title}</b>\n<size=55%>{spec.subtitle}</size>", 9f, new Vector2(10f, 3f));
            sign.transform.SetParent(location.transform, true);

            return location.transform;
        }

        static void BuildStatusLabel(GameObject agentGo)
        {
            float headHeight = 2f;
            var renderers = agentGo.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                headHeight = bounds.max.y - agentGo.transform.position.y;
            }

            // Bottom-aligned so the text grows upwards from just above the head, never into it.
            var label = CreateWorldText("Status Label", agentGo.transform.position + Vector3.up * (headHeight + 0.4f),
                "Thinking...", 10f, new Vector2(14f, 3f));
            label.alignment = TextAlignmentOptions.Bottom;
            label.rectTransform.pivot = new Vector2(0.5f, 0f);
            label.fontSharedMaterial = GetOverlayTextMaterial(label.font);
            label.transform.SetParent(agentGo.transform, true);
            label.outlineWidth = 0.25f;
            label.outlineColor = new Color32(0, 0, 0, 255);

            var status = label.gameObject.AddComponent<NpcStatusLabel>();
            var so = new SerializedObject(status);
            so.FindProperty("agent").objectReferenceValue = agentGo.GetComponent<GoapAgent>();
            so.FindProperty("label").objectReferenceValue = label;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static TextMeshPro CreateWorldText(string name, Vector3 position, string text, float fontSize, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.position = position;

            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.color = Color.white;
            tmp.rectTransform.sizeDelta = size;

            go.AddComponent<FaceCamera>();
            return tmp;
        }

        // ---- HUD ---------------------------------------------------------------------------------

        static void BuildHud(GoapAgent agent)
        {
            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            // Panel anchored to the top centre.
            var panel = CreateUi("NPC Stats", canvasGo.transform);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            panel.pivot = new Vector2(0.5f, 1f);
            panel.anchoredPosition = new Vector2(0, -16);
            panel.sizeDelta = new Vector2(560, 248);
            panel.gameObject.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.11f, 0.82f);

            var title = CreateText("Title", panel, $"<b>{agent.gameObject.name}</b>", 26, TextAlignmentOptions.Center);
            Place(title.rectTransform, 12, 34);

            var (healthFill, healthValue) = CreateBar("Health", panel, 54, new Color(0.85f, 0.30f, 0.30f));
            var (staminaFill, staminaValue) = CreateBar("Stamina", panel, 88, new Color(0.95f, 0.75f, 0.25f));
            var (sleepinessFill, sleepinessValue) = CreateBar("Sleepiness", panel, 122, new Color(0.45f, 0.55f, 0.95f));

            var goal = CreateText("Goal", panel, "Goal: -", 20, TextAlignmentOptions.Left);
            Place(goal.rectTransform, 156, 26, 20);
            var action = CreateText("Action", panel, "Action: -", 20, TextAlignmentOptions.Left);
            Place(action.rectTransform, 184, 26, 20);
            var plan = CreateText("Plan", panel, "Next: -", 17, TextAlignmentOptions.Left);
            plan.color = new Color(1, 1, 1, 0.65f);
            Place(plan.rectTransform, 214, 24, 20);

            var hud = canvasGo.AddComponent<NpcStatsHud>();
            var so = new SerializedObject(hud);
            so.FindProperty("agent").objectReferenceValue = agent;
            so.FindProperty("healthFill").objectReferenceValue = healthFill;
            so.FindProperty("healthValue").objectReferenceValue = healthValue;
            so.FindProperty("staminaFill").objectReferenceValue = staminaFill;
            so.FindProperty("staminaValue").objectReferenceValue = staminaValue;
            so.FindProperty("sleepinessFill").objectReferenceValue = sleepinessFill;
            so.FindProperty("sleepinessValue").objectReferenceValue = sleepinessValue;
            so.FindProperty("goalText").objectReferenceValue = goal;
            so.FindProperty("actionText").objectReferenceValue = action;
            so.FindProperty("planText").objectReferenceValue = plan;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // A row: "Health" label, a bar whose fill width tracks the stat, and the numeric value.
        static (RectTransform fill, TMP_Text value) CreateBar(string name, RectTransform panel, float top, Color color)
        {
            var label = CreateText($"{name} Label", panel, name, 19, TextAlignmentOptions.Left);
            Place(label.rectTransform, top, 26, 20, 100);

            var back = CreateUi($"{name} Bar", panel);
            Place(back, top + 3, 20, 120, 360);
            back.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.12f);

            var fill = CreateUi("Fill", back);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            fill.gameObject.AddComponent<Image>().color = color;

            var value = CreateText($"{name} Value", panel, "100", 19, TextAlignmentOptions.Right);
            Place(value.rectTransform, top, 26, 490, 50);

            return (fill, value);
        }

        static RectTransform CreateUi(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, TextAlignmentOptions align)
        {
            var rt = CreateUi(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.color = Color.white;
            return tmp;
        }

        // Positions a rect inside the 560px-wide panel by its top edge. Width 0 = full width.
        static void Place(RectTransform rt, float top, float height, float left = 0, float width = 0)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(width > 0 ? width : 560 - left * 2, height);
        }

        // ---- Assets ------------------------------------------------------------------------------

        static Material GetMaterial(string name, Color color)
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Demo");

            string path = $"{MaterialsFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // A copy of the font's material using TMP's overlay shader, which ignores depth so the
        // NPC's label stays visible when the NPC walks behind a building.
        static Material GetOverlayTextMaterial(TMP_FontAsset font)
        {
            string path = $"{MaterialsFolder}/NPC Label Overlay.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(font.material);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.shader = Shader.Find("TextMeshPro/Distance Field Overlay");
            mat.SetTexture("_MainTex", font.material.GetTexture("_MainTex"));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void BakeNavMesh(GameObject environment)
        {
            var surface = environment.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            surface.BuildNavMesh();

            string folder = ScenePath.Substring(0, ScenePath.Length - ".unity".Length);
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/Scenes", "NPC_Demo");

            string dataPath = $"{folder}/NavMesh.asset";
            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(surface.navMeshData, dataPath);
            EditorUtility.SetDirty(surface);
        }

        static void AddToBuildSettings()
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == ScenePath)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
