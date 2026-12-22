using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Warlander.Deedplanner.Ui;
using Warlander.Deedplanner.Ui.Widgets;

namespace Warlander.Deedplanner.Editing.Tests
{
    public class CaveUiPrefabTests
    {
        [Test]
        public void CaveToolbeltUsesFourButtonGroundLayoutWithCullingEnabled()
        {
            const string path = "Assets/Prefabs/MainScene/Tabs/Caves Tab.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform tools = root.transform.Find("Toolbelt/Tools Vertical");
                Transform wrapper = tools.Find("Culling Wrapper");
                Toggle offToggle = wrapper.Find("Culling Off Toggle Button").GetComponent<Toggle>();
                Toggle onToggle = wrapper.Find("Culling On Toggle Button").GetComponent<Toggle>();
                Image offIcon = wrapper.Find("Culling Off Toggle Button/Icon").GetComponent<Image>();
                Image onIcon = wrapper.Find("Culling On Toggle Button/Icon").GetComponent<Image>();

                Assert.That(tools.childCount, Is.EqualTo(2));
                Assert.That(wrapper.childCount, Is.EqualTo(2));
                Assert.That(offToggle.group, Is.SameAs(onToggle.group));
                Assert.That(offToggle.isOn, Is.False);
                Assert.That(onToggle.isOn, Is.True);
                Assert.That(AssetDatabase.GetAssetPath(offIcon.sprite),
                    Is.EqualTo("Assets/Graphics/GUI/Icons/034-cave-culling-off.png"));
                Assert.That(AssetDatabase.GetAssetPath(onIcon.sprite),
                    Is.EqualTo("Assets/Graphics/GUI/Icons/035-cave-culling-on.png"));
                var offTooltip = new SerializedObject(offToggle.GetComponent<HoverTooltip>());
                var onTooltip = new SerializedObject(onToggle.GetComponent<HoverTooltip>());
                Assert.That(offTooltip.FindProperty("text").stringValue, Does.Contain("backfaces"));
                Assert.That(onTooltip.FindProperty("text").stringValue, Does.Contain("backfaces"));
                Assert.That(root.transform.Find("Cave Culling Box"), Is.Null);

                var view = new SerializedObject(root.GetComponent<CaveUpdaterView>());
                Assert.That(view.FindProperty("_cullingOffToggle").objectReferenceValue,
                    Is.SameAs(offToggle));
                Assert.That(view.FindProperty("_cullingOnToggle").objectReferenceValue,
                    Is.SameAs(onToggle));

                var caveView = root.GetComponent<CaveUpdaterView>();
                caveView.SetCullingEnabled(false);
                Assert.That(offToggle.isOn, Is.True);
                Assert.That(onToggle.isOn, Is.False);
                caveView.SetCullingEnabled(true);
                Assert.That(offToggle.isOn, Is.False);
                Assert.That(onToggle.isOn, Is.True);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void CaveHeightControlsExposeCeilingPreservationAndClearanceTooltip()
        {
            const string path = "Assets/Prefabs/MainScene/Tabs/Height Tab.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform preserveBox = root.transform.Find("Preserve Cave Ceiling Box");
                Toggle preserveToggle = preserveBox.Find("Preserve Cave Ceiling Checkbox")
                    .GetComponent<Toggle>();
                Transform clearanceToggle = root.transform.Find(
                    "Cave Height Modes Toggle Group/Cave Clearance Toggle");
                Transform caveModes = clearanceToggle.parent;
                HorizontalLayoutGroup caveModesLayout = caveModes.GetComponent<HorizontalLayoutGroup>();

                Assert.That(preserveToggle.isOn, Is.False);
                Assert.That(caveModes.GetComponent<VerticalLayoutGroup>(), Is.Null);
                Assert.That(caveModesLayout, Is.Not.Null);
                Assert.That(caveModesLayout.spacing, Is.Zero);
                Assert.That(caveModesLayout.childControlWidth, Is.True);
                Assert.That(caveModesLayout.childForceExpandWidth, Is.True);
                var preserveTooltip = new SerializedObject(preserveBox.GetComponent<HoverTooltip>());
                var clearanceTooltip = new SerializedObject(clearanceToggle.GetComponent<HoverTooltip>());
                Assert.That(preserveTooltip.FindProperty("text").stringValue,
                    Does.Contain("absolute ceiling height"));
                Assert.That(clearanceTooltip.FindProperty("text").stringValue,
                    Does.Contain("absolute ceiling heights"));

                var view = new SerializedObject(root.GetComponent<HeightUpdaterView>());
                Assert.That(view.FindProperty("_preserveCaveCeilingToggle").objectReferenceValue,
                    Is.SameAs(preserveToggle));
                Assert.That(view.FindProperty("_preserveCaveCeilingTransform").objectReferenceValue,
                    Is.SameAs(preserveBox));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void CaveLevelButtonsIncludeAllSevenStoreys()
        {
            const string path = "Assets/Prefabs/MainScene/Height Chooser.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int[] caveLevels = root.GetComponentsInChildren<LevelToggle>(true)
                    .Select(toggle => new SerializedObject(toggle).FindProperty("_level").intValue)
                    .Where(level => level < 0)
                    .OrderBy(level => level)
                    .ToArray();

                Assert.That(caveLevels, Is.EqualTo(Enumerable.Range(-7, 7)));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void HeightChooserFitsTheSidebarAtGuiScaleNine()
        {
            const string path = "Assets/Prefabs/MainScene/Height Chooser.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var chooser = (RectTransform)root.transform;
                float height = Constants.DefaultGuiHeight * (9 * Constants.GuiScaleUnitsToRealScale);
                chooser.sizeDelta = new Vector2(40, height);
                LayoutRebuilder.ForceRebuildLayoutImmediate(chooser);

                Assert.That(LayoutUtility.GetMinHeight(chooser), Is.LessThanOrEqualTo(height));
                var levels = (RectTransform)chooser.Find("Heights Panel");
                var windows = (RectTransform)chooser.Find("Windows Panel");
                Assert.That(LayoutUtility.GetMinHeight(levels), Is.LessThanOrEqualTo(levels.rect.height));
                Assert.That(windows.rect.height, Is.GreaterThanOrEqualTo(LayoutUtility.GetMinHeight(windows)));
                Vector3 bottom = chooser.InverseTransformPoint(windows.TransformPoint(windows.rect.min));
                Assert.That(bottom.y, Is.GreaterThanOrEqualTo(chooser.rect.yMin - 0.01f));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void CaveSelectorKeepsSizesWhenSceneOverridesResetChildRects()
        {
            const string path = "Assets/Prefabs/MainScene/Height Chooser.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                RectTransform panel = (RectTransform)root.transform.Find("Heights Panel");
                foreach (RectTransform child in panel)
                {
                    child.sizeDelta = Vector2.zero;
                }
                panel.sizeDelta = new Vector2(40, 683);
                LayoutRebuilder.ForceRebuildLayoutImmediate(panel);

                foreach (RectTransform child in panel)
                {
                    if (!child.gameObject.activeSelf) continue;
                    Assert.That(child.rect.width, Is.EqualTo(40));
                    Assert.That(child.rect.height,
                        Is.EqualTo(child.GetComponent<Toggle>() == null ? 16 : 28));
                }
                Assert.That(panel.GetComponent<VerticalLayoutGroup>().preferredHeight, Is.EqualTo(676));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void CaveLevelButtonsDoNotShowObsoleteUnavailableTooltip()
        {
            const string path = "Assets/Prefabs/MainScene/Height Chooser.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (LevelToggle levelToggle in root.GetComponentsInChildren<LevelToggle>(true))
                {
                    var serialized = new SerializedObject(levelToggle);
                    if (serialized.FindProperty("_level").intValue < 0)
                    {
                        Assert.That(levelToggle.GetComponentsInChildren<HoverTooltip>(true), Is.Empty);
                    }
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void GroundAndCaveTabsUseRealmSwappedSlot()
        {
            const string path = "Assets/Prefabs/MainScene/Tab Toggles Panel.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                TabReference[] tabs = root.GetComponentsInChildren<TabReference>(true);
                TabReference ground = tabs.Single(tab => tab.Tab == Tab.Ground);
                TabReference caves = tabs.Single(tab => tab.Tab == Tab.Caves);

                Assert.That(ground.gameObject.activeSelf, Is.True);
                Assert.That(caves.gameObject.activeSelf, Is.False);

                VisibleTabsToggler toggler = root.GetComponent<VisibleTabsToggler>();
                Assert.That(toggler, Is.Not.Null);

                SerializedObject serializedToggler = new SerializedObject(toggler);
                Assert.That(serializedToggler.FindProperty("groundToggle").objectReferenceValue,
                    Is.SameAs(ground.GetComponent<Toggle>()));
                Assert.That(serializedToggler.FindProperty("cavesToggle").objectReferenceValue,
                    Is.SameAs(caves.GetComponent<Toggle>()));

                RectTransform groundOrb = ground.transform.Find("SelectedOrb").GetComponent<RectTransform>();
                RectTransform cavesOrb = caves.transform.Find("SelectedOrb").GetComponent<RectTransform>();
                Assert.That(cavesOrb.anchoredPosition, Is.EqualTo(groundOrb.anchoredPosition));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void HeightInstructionsUseConciseSettingDescriptions()
        {
            const string path = "Assets/Prefabs/MainScene/Tabs/Height Tab.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                TMP_Text[] instructions = root.GetComponentsInChildren<TMP_Text>(true)
                    .Where(label => label.text.StartsWith("Drag sensitivity controls"))
                    .ToArray();

                Assert.That(instructions, Has.Length.EqualTo(2));
                foreach (TMP_Text instruction in instructions)
                {
                    Assert.That(instruction.text, Does.StartWith(
                        "Drag sensitivity controls how quickly heights change while dragging.\n\n"
                        + "Respect original slopes preserves existing slope differences while editing."));
                    Assert.That(instruction.text, Does.Contain("editing.\n\n1."));
                    Assert.That(instruction.text, Does.Not.Contain("editing.\n\n\n1."));
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
