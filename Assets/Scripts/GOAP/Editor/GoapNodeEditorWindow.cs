using System.Linq;
using GoapSystem.Data;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoapSystem
{
    // The node editor window: "GOAP/Open Node Editor". Hosts a left-hand Profile tab strip, the
    // graph in the middle, and a 320px inline inspector on the right that shows the currently
    // selected node's asset fields, so beliefs/actions/goals/strategies can be created, wired, and
    // edited without leaving the window.
    //
    // Tabs are one per GoapProfileDefinition ("Holder") asset found in the project — e.g. NPC,
    // Enemy, Pet — plus a "+ New Profile" entry to create another. Selecting a tab filters the graph
    // down to that Profile's own beliefs/actions/goals (Strategies always show, since they're global/
    // shared across every Profile); creating a new Belief/Action/Goal node while a tab is active
    // automatically adds it to that Profile and files it under that Profile's own subfolder.
    public class GoapNodeEditorWindow : EditorWindow
    {
        GoapGraphView graphView;
        VisualElement tabPanel;
        GoapNode selectedNode;
        Editor cachedEditor;

        [MenuItem("GOAP/Open Node Editor")]
        public static void Open()
        {
            var window = GetWindow<GoapNodeEditorWindow>();
            window.titleContent = new GUIContent("GOAP Node Editor");
            window.minSize = new Vector2(900, 500);
        }

        void OnEnable()
        {
            BuildLayout();
        }

        void OnDisable()
        {
            if (cachedEditor != null)
            {
                DestroyImmediate(cachedEditor);
                cachedEditor = null;
            }
        }

        void BuildLayout()
        {
            rootVisualElement.Clear();

            var root = new VisualElement();
            root.style.flexDirection = FlexDirection.Column;
            root.style.flexGrow = 1;
            rootVisualElement.Add(root);

            var toolbar = new Toolbar();

            var arrangeButton = new ToolbarButton(() => graphView?.AutoArrange()) { text = "Auto Arrange" };
            arrangeButton.tooltip = "Lay the graph out as left-to-right plan chains ending at the goals.";
            toolbar.Add(arrangeButton);

            var helpLabel = new Label("Right-click canvas to create nodes. Drag from a port to wire beliefs/actions/goals/strategies together.");
            helpLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            helpLabel.style.marginLeft = 8;
            helpLabel.style.color = new Color(1, 1, 1, 0.6f);
            toolbar.Add(helpLabel);

            root.Add(toolbar);

            var body = new VisualElement();
            body.style.flexDirection = FlexDirection.Row;
            body.style.flexGrow = 1;
            root.Add(body);

            tabPanel = new VisualElement();
            tabPanel.style.width = 160;
            tabPanel.style.flexShrink = 0;
            tabPanel.style.borderRightWidth = 1;
            tabPanel.style.borderRightColor = new Color(0, 0, 0, 0.4f);
            body.Add(tabPanel);

            graphView = new GoapGraphView { style = { flexGrow = 1 } };
            graphView.NodeSelected += OnNodeSelected;
            graphView.NodeDeselected += OnNodeDeselected;
            body.Add(graphView);

            var inspectorPanel = new VisualElement();
            inspectorPanel.style.width = 320;
            inspectorPanel.style.flexShrink = 0;
            inspectorPanel.style.borderLeftWidth = 1;
            inspectorPanel.style.borderLeftColor = new Color(0, 0, 0, 0.4f);

            var inspectorContainer = new IMGUIContainer(DrawInspector);
            inspectorPanel.Add(inspectorContainer);

            body.Add(inspectorPanel);

            BuildTabs();
        }

        void BuildTabs()
        {
            if (tabPanel == null) return;
            tabPanel.Clear();

            var header = new Label("Profiles");
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            header.style.marginLeft = 6;
            header.style.marginTop = 6;
            header.style.marginBottom = 4;
            tabPanel.Add(header);

            var profiles = graphView.DiscoverProfiles().OrderBy(p => p.ProfileName).ToList();

            foreach (var profile in profiles)
            {
                var button = new Button(() => SelectProfile(profile)) { text = profile.ProfileName };
                StyleTabButton(button, isActive: profile == graphView.ActiveProfile);
                tabPanel.Add(button);
            }

            var addButton = new Button(CreateNewProfile) { text = "+ New Profile" };
            addButton.style.marginLeft = 4;
            addButton.style.marginRight = 4;
            addButton.style.marginTop = 8;
            tabPanel.Add(addButton);

            // Auto-select a tab if none is active yet (e.g. right after opening the window).
            if (graphView.ActiveProfile == null && profiles.Count > 0)
            {
                SelectProfile(profiles[0]);
            }
        }

        void SelectProfile(GoapProfileDefinition profile)
        {
            graphView.SetActiveProfile(profile);
            BuildTabs();
        }

        static void StyleTabButton(Button button, bool isActive)
        {
            button.style.marginLeft = 4;
            button.style.marginRight = 4;
            button.style.marginBottom = 2;
            button.style.unityTextAlign = TextAnchor.MiddleLeft;
            button.style.backgroundColor = isActive ? new Color(0.20f, 0.45f, 0.24f) : new Color(0.24f, 0.24f, 0.24f);
            button.style.color = Color.white;

            Color borderColor = isActive ? new Color(0.4f, 0.85f, 0.45f) : new Color(0, 0, 0, 0);
            float borderWidth = isActive ? 2 : 0;
            button.style.borderTopColor = borderColor;
            button.style.borderBottomColor = borderColor;
            button.style.borderLeftColor = borderColor;
            button.style.borderRightColor = borderColor;
            button.style.borderTopWidth = borderWidth;
            button.style.borderBottomWidth = borderWidth;
            button.style.borderLeftWidth = borderWidth;
            button.style.borderRightWidth = borderWidth;
        }

        void CreateNewProfile()
        {
            string path = EditorUtility.SaveFilePanelInProject("Create GOAP Profile", "New Profile", "asset",
                "Choose a name and location for the new Profile asset.", "Assets/GOAP/Profiles");
            if (string.IsNullOrEmpty(path)) return;

            var profile = ScriptableObject.CreateInstance<GoapProfileDefinition>();
            AssetDatabase.CreateAsset(profile, path);
            AssetDatabase.SaveAssets();

            SelectProfile(profile);
        }

        void OnNodeSelected(GoapNode node)
        {
            if (cachedEditor != null)
            {
                DestroyImmediate(cachedEditor);
                cachedEditor = null;
            }

            selectedNode = node;
            if (selectedNode != null && selectedNode.Asset != null)
            {
                cachedEditor = Editor.CreateEditor(selectedNode.Asset);
            }

            Repaint();
        }

        void OnNodeDeselected()
        {
            if (cachedEditor != null)
            {
                DestroyImmediate(cachedEditor);
                cachedEditor = null;
            }

            selectedNode = null;
            Repaint();
        }

        void DrawInspector()
        {
            EditorGUILayout.Space(6);

            if (selectedNode == null || cachedEditor == null || selectedNode.Asset == null)
            {
                EditorGUILayout.HelpBox("Select a node to edit its fields here.", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField(selectedNode.title, EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            EditorGUI.BeginChangeCheck();
            cachedEditor.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck())
            {
                selectedNode.RefreshTitleAndSubtitle();
                graphView.MarkDirtyRepaint();
            }
        }
    }
}
